//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//
namespace Jeninnet.CQRS.Scheduling;

/// <summary>Headers added to scheduled messages.</summary>
public static class SchedulerHeaders {
    /// <summary>Header carrying the schedule key.</summary>
    public const string Key = "x-cqrs-schedule-key";
}

/// <summary>Outcome of one scheduler poll.</summary>
/// <param name="Leased">Rows leased.</param>
/// <param name="Fired">Rows published successfully.</param>
/// <param name="Retried">Rows left pending after a failed publish.</param>
public readonly record struct SchedulerBatchResult(int Leased, int Fired, int Retried) {
    /// <summary>
    /// Gets whether this worker held scheduler leadership for the poll. Always true when leader
    /// election is disabled.
    /// </summary>
    public bool IsLeader { get; init; } = true;
}

/// <summary>
/// Hosted persistent scheduler worker. It leases due rows, publishes through
/// <see cref="IMessageTransport"/>, deletes one-shot rows, and re-arms recurring rows from their
/// cron expression. A failed publish is retried with exponential backoff.
/// </summary>
public sealed class SchedulerWorker : BackgroundService {
    private static readonly Action<ILogger, Exception?> _loopFailed =
        LoggerMessage.Define(LogLevel.Warning, new EventId(1, "SchedulerLoopFailed"), "Scheduler poll failed; the next tick retries.");
    private static readonly Action<ILogger, string, Exception?> _leaderAcquired =
        LoggerMessage.Define<string>(LogLevel.Information, new EventId(2, "SchedulerLeaderAcquired"), "Scheduler worker '{Owner}' acquired leadership.");
    private static readonly Action<ILogger, string, Exception?> _leaderLost =
        LoggerMessage.Define<string>(LogLevel.Warning, new EventId(3, "SchedulerLeaderLost"), "Scheduler worker '{Owner}' lost leadership; another worker owns the lease.");
    private static readonly Action<ILogger, Exception?> _leaderReleaseFailed =
        LoggerMessage.Define(LogLevel.Warning, new EventId(4, "SchedulerLeaderReleaseFailed"), "Scheduler leadership release failed; the lease will expire.");

    private readonly ISchedulerStore _store;
    private readonly IMessageTransport _transport;
    private readonly IMessageSerializerRegistry _serializers;
    private readonly SchedulerOptions _options;
    private readonly TimeProvider _clock;
    private readonly SchedulerMetrics _metrics;
    private readonly TenantAccessor? _tenant;
    private readonly ILogger<SchedulerWorker>? _logger;
    private readonly ISchedulerLeaderStore? _leaderStore;
    private volatile bool _isLeader = true;

    /// <summary>Initializes the worker.</summary>
    /// <param name="store">The persistent schedule store.</param>
    /// <param name="transport">The transport used to publish due rows.</param>
    /// <param name="serializers">The content-type registry.</param>
    /// <param name="options">Poll/lease/retry options.</param>
    /// <param name="clock">The clock used for due/backoff.</param>
    /// <param name="metrics">The scheduler instruments.</param>
    /// <param name="tenant">The ambient tenant adapter; <see langword="null"/> without tenancy.</param>
    /// <param name="logger">Optional logger for retryable failures.</param>
    /// <param name="leaderStore">Optional scheduler leadership store; required when leader election is enabled.</param>
    public SchedulerWorker(
        ISchedulerStore store,
        IMessageTransport transport,
        IMessageSerializerRegistry serializers,
        IOptions<SchedulerOptions> options,
        TimeProvider clock,
        SchedulerMetrics metrics,
        TenantAccessor? tenant = null,
        ILogger<SchedulerWorker>? logger = null,
        ISchedulerLeaderStore? leaderStore = null) {
        _store = store ?? throw new ArgumentNullException(nameof(store));
        _transport = transport ?? throw new ArgumentNullException(nameof(transport));
        _serializers = serializers ?? throw new ArgumentNullException(nameof(serializers));
        _clock = clock ?? throw new ArgumentNullException(nameof(clock));
        _metrics = metrics ?? throw new ArgumentNullException(nameof(metrics));
        _tenant = tenant;
        _logger = logger;
        _leaderStore = leaderStore;
        _options = Validate((options ?? throw new ArgumentNullException(nameof(options))).Value);

        if(_options.LeaderElectionEnabled && _leaderStore is null) {
            throw new InvalidOperationException(
                "Scheduler leader election is enabled but no ISchedulerLeaderStore is registered. Call AddCqrsSchedulerLeaderElection() for a single host or AddCqrsEfSchedulerLeaderElection() for multiple hosts.");
        }

        _isLeader = !_options.LeaderElectionEnabled;
        Owner = StringCompat.IsNullOrWhiteSpace(_options.OwnerId)
            ? $"{Environment.MachineName}:{ProcessIdentity.Id}:{Guid.NewGuid():N}"
            : _options.OwnerId;
    }

    /// <summary>Gets the lease owner id.</summary>
    public string Owner { get; }

    /// <summary>
    /// Gets whether this worker currently holds scheduler leadership. Always true when leader
    /// election is disabled. The store is authoritative; this is the worker's last observed state.
    /// </summary>
    public bool IsLeader => _isLeader;

    /// <summary>Leases and processes one due batch; exposed for tests and operators.</summary>
    /// <param name="cancellationToken">Stops between rows.</param>
    public async Task<SchedulerBatchResult> RunOnceAsync(CancellationToken cancellationToken = default) {
        var now = _clock.GetUtcNow();

        if(!await EnsureLeadershipAsync(now, cancellationToken).ConfigureAwait(false)) {
            return new SchedulerBatchResult(0, 0, 0) { IsLeader = false };
        }

        var leases = await _store.LeaseDueAsync(
            Owner,
            _options.BatchSize,
            now,
            _options.LeaseDuration,
            cancellationToken).ConfigureAwait(false);

        if(leases.Count is 0) {
            return new SchedulerBatchResult(0, 0, 0);
        }

        var fired = 0;
        var retried = 0;

        foreach(var lease in leases) {
            if(cancellationToken.IsCancellationRequested) {
                break;
            }

            var outcome = await ProcessLeaseAsync(lease, cancellationToken).ConfigureAwait(false);

            if(outcome) {
                fired++;
            } else {
                retried++;
            }
        }

        return new SchedulerBatchResult(leases.Count, fired, retried);
    }

    /// <summary>Acquires or renews scheduler leadership when leader election is enabled.</summary>
    /// <param name="now">The current UTC time.</param>
    /// <param name="cancellationToken">Cancels the leadership store call.</param>
    /// <returns><see langword="true"/> when this worker may process the batch.</returns>
    private async Task<bool> EnsureLeadershipAsync(DateTimeOffset now, CancellationToken cancellationToken) {
        if(!_options.LeaderElectionEnabled) {
            _isLeader = true;

            return true;
        }

        var leader = await _leaderStore!.TryAcquireAsync(
            _options.LeaderScope,
            Owner,
            now,
            _options.LeaderLeaseDuration,
            cancellationToken).ConfigureAwait(false);

        if(leader is null) {
            if(_isLeader) {
                _isLeader = false;
                if(_logger is not null) {
                    _leaderLost(_logger, Owner, null);
                }
            }

            return false;
        }

        if(!_isLeader) {
            _isLeader = true;
            if(_logger is not null) {
                _leaderAcquired(_logger, Owner, null);
            }
        }

        return true;
    }

    /// <summary>
    /// Publishes one leased row and updates the store. Exposed so an in-flight cancellation test
    /// can retain a lease, cancel the schedule, and still observe the current execution.
    /// </summary>
    /// <param name="lease">The leased row.</param>
    /// <param name="cancellationToken">Cancels the publish.</param>
    /// <returns><see langword="true"/> when the row fired; <see langword="false"/> when it was retried.</returns>
    public async Task<bool> ProcessLeaseAsync(SchedulerLease lease, CancellationToken cancellationToken = default) {
        Guard.NotNull(lease);

        using var tenantScope = _tenant?.EnterScope(lease.Message.TenantId);

        try {
            var messageType = Type.GetType(lease.Message.MessageType, throwOnError: false)
                ?? throw new SchedulerMessageTypeException(lease.Message.MessageType, lease.Message.Key);
            var message = _serializers.Deserialize(lease.Message.Payload, messageType, lease.Message.ContentType)
                ?? throw new InvalidOperationException($"Scheduled message '{lease.Message.Key}' did not deserialize.");

            await _transport.PublishAsync(
                message,
                messageType,
                new TransportMessageOptions {
                    TenantId = _tenant?.Resolve(lease.Message.TenantId),
                    TraceContext = lease.Message.TraceContext,
                    Headers = new Dictionary<string, string>(StringComparer.Ordinal) {
                        [SchedulerHeaders.Key] = lease.Message.Key,
                    },
                },
                cancellationToken).ConfigureAwait(false);

            _metrics.RecordFired(lease.Message.Kind, messageType.Name);

            if(lease.Message.Kind is ScheduledMessageKind.OneShot) {
                await _store.CompleteAsync(lease.Message.Key, lease.Owner, lease.Message.Version, cancellationToken).ConfigureAwait(false);
            } else {
                var cron = CronExpression.Parse(lease.Message.CronExpression
                    ?? throw new InvalidOperationException($"Recurring schedule '{lease.Message.Key}' has no cron expression."));
                var timeZone = StringCompat.IsNullOrWhiteSpace(lease.Message.TimeZoneId)
                    ? TimeZoneInfo.Utc
                    : TimeZoneInfo.FindSystemTimeZoneById(lease.Message.TimeZoneId);
                var next = cron.GetNextOccurrence(lease.Message.NextRunUtc, timeZone);
                await _store.ScheduleNextAsync(lease.Message.Key, lease.Owner, lease.Message.Version, next, cancellationToken).ConfigureAwait(false);
            }

            return true;
        }
        catch(OperationCanceledException) when(cancellationToken.IsCancellationRequested) {
            throw;
        }
        catch(Exception exception) {
            var attempts = lease.Message.Attempts + 1;
            _metrics.RecordFailed(lease.Message.Kind, lease.Message.MessageType);
            await _store.FailAsync(
                lease.Message.Key,
                lease.Owner,
                lease.Message.Version,
                exception,
                attempts,
                _clock.GetUtcNow() + NextDelay(attempts),
                cancellationToken).ConfigureAwait(false);

            return false;
        }
    }

    /// <inheritdoc />
    protected override async Task ExecuteAsync(CancellationToken stoppingToken) {
        try {
            await PollAsync(stoppingToken).ConfigureAwait(false);
        }
        finally {
            await ReleaseLeadershipAsync().ConfigureAwait(false);
        }
    }

    private async Task PollAsync(CancellationToken stoppingToken) {
        while(!stoppingToken.IsCancellationRequested) {
            try {
                await RunOnceAsync(stoppingToken).ConfigureAwait(false);
            }
            catch(OperationCanceledException) when(stoppingToken.IsCancellationRequested) {
                return;
            }
            catch(Exception exception) {
                // A store or transport outage must not kill the host; the next poll retries.
                if(_logger is not null) {
                    _loopFailed(_logger, exception);
                }
            }

            try {
                await _clock.DelayAsync(_options.PollInterval, stoppingToken).ConfigureAwait(false);
            }
            catch(OperationCanceledException) when(stoppingToken.IsCancellationRequested) {
                return;
            }
        }
    }

    private async Task ReleaseLeadershipAsync() {
        if(!_options.LeaderElectionEnabled || _leaderStore is null) {
            return;
        }

        try {
            await _leaderStore.ReleaseAsync(_options.LeaderScope, Owner, CancellationToken.None).ConfigureAwait(false);
        }
        catch(Exception exception) {
            if(_logger is not null) {
                _leaderReleaseFailed(_logger, exception);
            }
        }
    }

    private TimeSpan NextDelay(int attempts) {
        var seconds = _options.InitialRetryDelay.TotalSeconds * Math.Pow(_options.BackoffMultiplier, attempts - 1);

        return TimeSpan.FromSeconds(Math.Min(seconds, _options.MaxRetryDelay.TotalSeconds));
    }

    private static SchedulerOptions Validate(SchedulerOptions options) {
        if(options.BatchSize < 1) {
            throw new ArgumentOutOfRangeException(nameof(options), options.BatchSize, "BatchSize must be at least 1.");
        }

        if(options.PollInterval <= TimeSpan.Zero) {
            throw new ArgumentOutOfRangeException(nameof(options), options.PollInterval, "PollInterval must be greater than zero.");
        }

        if(options.LeaseDuration <= TimeSpan.Zero) {
            throw new ArgumentOutOfRangeException(nameof(options), options.LeaseDuration, "LeaseDuration must be greater than zero.");
        }

        if(options.InitialRetryDelay <= TimeSpan.Zero) {
            throw new ArgumentOutOfRangeException(nameof(options), options.InitialRetryDelay, "InitialRetryDelay must be greater than zero.");
        }

        if(options.MaxRetryDelay < options.InitialRetryDelay) {
            throw new ArgumentOutOfRangeException(nameof(options), options.MaxRetryDelay, "MaxRetryDelay must be at least InitialRetryDelay.");
        }

        if(options.BackoffMultiplier < 1) {
            throw new ArgumentOutOfRangeException(nameof(options), options.BackoffMultiplier, "BackoffMultiplier must be at least 1.");
        }

        if(options.LeaderElectionEnabled) {
            if(options.LeaderLeaseDuration <= options.PollInterval) {
                throw new ArgumentOutOfRangeException(
                    nameof(options),
                    options.LeaderLeaseDuration,
                    "LeaderLeaseDuration must be longer than PollInterval so a live leader renews before another host can take over.");
            }

            if(StringCompat.IsNullOrWhiteSpace(options.LeaderScope)) {
                throw new ArgumentOutOfRangeException(nameof(options), options.LeaderScope, "LeaderScope must not be empty when leader election is enabled.");
            }
        }

        return options;
    }
}
