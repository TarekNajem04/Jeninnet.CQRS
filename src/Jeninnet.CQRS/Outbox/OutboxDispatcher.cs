//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//
namespace Jeninnet.CQRS.Outbox;

/// <summary>
/// Retries pending outbox messages through the <see cref="IMessageRelay"/> seam using the same
/// lease, attempt, exponential-backoff, and poison-threshold policy as the transport relay.
/// Every leased entry is delivered at least once; a failed relay is released under backoff, and
/// at <see cref="OutboxRelayOptions.MaxAttempts"/> the row moves to the dead-letter store when one
/// is registered. Without a dead-letter store the row stays pending under the capped backoff.
/// When <c>AddCqrsOutboxRelay&lt;TTransport&gt;()</c> enables the transport relay, this in-process
/// dispatcher stands down so the relay is the only transport publisher.
/// </summary>
/// <param name="store">The outbox store. Never <see langword="null"/>.</param>
/// <param name="scopes">Used to open one scope per message. Never <see langword="null"/>.</param>
/// <param name="relay">Executes each message envelope. Never <see langword="null"/>.</param>
/// <param name="options">The polling options. Never <see langword="null"/>.</param>
/// <param name="clock">The clock used for leases and retry delays. Never <see langword="null"/>.</param>
/// <param name="relayOptions">The relay ownership and retry policy. Never <see langword="null"/>.</param>
/// <param name="tenant">The ambient tenant adapter; <see langword="null"/> without tenancy.</param>
/// <param name="logger">Optional logger for retryable failures.</param>
/// <param name="deadLetters">
/// Optional dead-letter store; when present, poison rows are moved there instead of retrying
/// forever. <see langword="null"/> keeps them pending under the capped backoff.
/// </param>
public sealed class OutboxDispatcher(
    IOutboxStore store,
    IServiceScopeFactory scopes,
    IMessageRelay relay,
    IOptions<NotificationOutboxOptions> options,
    TimeProvider clock,
    IOptions<OutboxRelayOptions> relayOptions,
    TenantAccessor? tenant = null,
    ILogger<OutboxDispatcher>? logger = null,
    IDeadLetterStore? deadLetters = null) : BackgroundService {
    private static readonly TimeSpan _defaultInterval = TimeSpan.FromSeconds(5);
    private static readonly Action<ILogger, string, Exception?> _entryFailed =
        LoggerMessage.Define<string>(LogLevel.Warning, new EventId(1, "OutboxEntryFailed"), "Outbox message {Message} failed; it remains pending for retry.");
    private static readonly Action<ILogger, string, Exception?> _entryDeadLettered =
        LoggerMessage.Define<string>(LogLevel.Error, new EventId(3, "OutboxEntryDeadLettered"), "Outbox message {Message} reached the attempt limit and was moved to dead letters.");
    private static readonly Action<ILogger, Exception?> _loopFailed =
        LoggerMessage.Define(LogLevel.Warning, new EventId(2, "OutboxLoopFailed"), "Outbox dispatch loop failed; the next tick retries.");
    private static readonly Action<ILogger, Exception?> _releaseFailed =
        LoggerMessage.Define(LogLevel.Warning, new EventId(4, "OutboxReleaseFailed"), "Outbox lease release failed; the lease expires on its own.");
    private static readonly Action<ILogger, Exception?> _completionFailed =
        LoggerMessage.Define(LogLevel.Warning, new EventId(5, "OutboxCompletionFailed"), "The outbox message was delivered but its lease completion failed; it may be redelivered (at-least-once).");

    private readonly IOutboxStore _store = store ?? throw new ArgumentNullException(nameof(store));
    private readonly IServiceScopeFactory _scopes = scopes ?? throw new ArgumentNullException(nameof(scopes));
    private readonly IMessageRelay _relay = relay ?? throw new ArgumentNullException(nameof(relay));
    private readonly TimeProvider _clock = clock ?? throw new ArgumentNullException(nameof(clock));
    private readonly OutboxRelayOptions _relayOptions = Validate((relayOptions ?? throw new ArgumentNullException(nameof(relayOptions))).Value);
    private readonly bool _transportRelay = (relayOptions ?? throw new ArgumentNullException(nameof(relayOptions))).Value.Enabled;
    private readonly TenantAccessor? _tenant = tenant;
    private readonly ILogger<OutboxDispatcher>? _logger = logger;
    private readonly IDeadLetterStore? _deadLetters = deadLetters;
    private readonly string _owner = (relayOptions ?? throw new ArgumentNullException(nameof(relayOptions))).Value.OwnerId
        ?? $"cqrs-outbox-{Guid.NewGuid():N}";
    private readonly TimeSpan _interval = (options ?? throw new ArgumentNullException(nameof(options))).Value.PollInterval > TimeSpan.Zero
        ? options.Value.PollInterval
        : _defaultInterval;

    /// <summary>
    /// Delivers one leased batch. Entries that fail are released under backoff; at the attempt
    /// limit they move to dead letters when a store is registered. Returns the number delivered
    /// (including rows that reached the dead-letter store). When the transport relay owns the
    /// outbox this is a no-op, so the in-process dispatcher and the relay never deliver the same row.
    /// </summary>
    /// <param name="cancellationToken">Stops the pass between entries.</param>
    public async Task<int> DispatchPendingAsync(CancellationToken cancellationToken = default) {
        if(_transportRelay) {
            return 0;
        }

        var now = _clock.GetUtcNow();
        var leases = await _store.LeaseAsync(
            _owner,
            _relayOptions.BatchSize,
            _relayOptions.LeaseDuration,
            now,
            cancellationToken).ConfigureAwait(false);
        var delivered = 0;

        for(var index = 0; index < leases.Count; index++) {
            if(cancellationToken.IsCancellationRequested) {
                await ReleaseAsync(leases, index, CancellationToken.None).ConfigureAwait(false);
                cancellationToken.ThrowIfCancellationRequested();
            }

            var lease = leases[index];
            var messageName = lease.Envelope.Command.GetType().FullName ?? lease.Envelope.Command.GetType().Name;

            try {
                using var tenantScope = _tenant?.EnterScope(lease.Envelope.TenantId);
                using var scope = _scopes.CreateScope();
                await _relay.RelayAsync(lease.Envelope, scope.ServiceProvider, cancellationToken).ConfigureAwait(false);
            }
            catch(OperationCanceledException) when(cancellationToken.IsCancellationRequested) {
                await ReleaseAsync(leases, index, CancellationToken.None).ConfigureAwait(false);

                throw;
            }
            catch(Exception exception) {
                var attempts = lease.Attempts + 1;
                var poison = attempts >= _relayOptions.MaxAttempts;

                if(poison && _deadLetters is not null) {
                    var recorded = false;

                    try {
                        await _deadLetters.RecordAsync(lease.Envelope, exception, _clock.GetUtcNow(), cancellationToken).ConfigureAwait(false);
                        recorded = true;
                    }
                    catch(OperationCanceledException) when(cancellationToken.IsCancellationRequested) {
                        await ReleaseAsync(leases, index, CancellationToken.None).ConfigureAwait(false);

                        throw;
                    }
                    catch {
                        // The dead-letter write failed; keep the row pending under backoff.
                    }

                    if(recorded && await TryCompleteAsync(lease, cancellationToken).ConfigureAwait(false)) {
                        delivered++;

                        if(_logger is not null) {
                            _entryDeadLettered(_logger, messageName, exception);
                        }
                    } else if(!recorded) {
                        await FailAsync(lease, attempts, exception, cancellationToken).ConfigureAwait(false);

                        if(_logger is not null) {
                            _entryFailed(_logger, messageName, exception);
                        }
                    }

                    continue;
                }

                // At-least-once: the entry stays pending and a later poll retries it.
                await FailAsync(lease, attempts, exception, cancellationToken).ConfigureAwait(false);

                if(_logger is not null) {
                    _entryFailed(_logger, messageName, exception);
                }

                continue;
            }

            // Completion is not delivery: a store failure here means the message may be
            // redelivered (at-least-once), never that the relay failed.
            await TryCompleteAsync(lease, cancellationToken).ConfigureAwait(false);
            delivered++;
        }

        return delivered;
    }

    /// <inheritdoc />
    protected override async Task ExecuteAsync(CancellationToken stoppingToken) {
        if(_transportRelay) {
            return;
        }

        while(!stoppingToken.IsCancellationRequested) {
            try {
                await DispatchPendingAsync(stoppingToken).ConfigureAwait(false);
            }
            catch(OperationCanceledException) when(stoppingToken.IsCancellationRequested) {
                return;
            }
            catch(Exception exception) {
                // A store failure must not kill the host; the next tick retries.
                if(_logger is not null) {
                    _loopFailed(_logger, exception);
                }
            }

            try {
                await _clock.DelayAsync(_interval, stoppingToken).ConfigureAwait(false);
            }
            catch(OperationCanceledException) when(stoppingToken.IsCancellationRequested) {
                return;
            }
        }
    }

    private async Task<bool> TryCompleteAsync(OutboxLease lease, CancellationToken cancellationToken) {
        try {
            return await _store.CompleteLeaseAsync(lease.Key, _owner, _clock.GetUtcNow(), cancellationToken).ConfigureAwait(false);
        }
        catch(OperationCanceledException) when(cancellationToken.IsCancellationRequested) {
            if(_logger is not null) {
                _completionFailed(_logger, null);
            }

            return false;
        }
        catch(Exception exception) {
            if(_logger is not null) {
                _completionFailed(_logger, exception);
            }

            return false;
        }
    }

    private async Task FailAsync(OutboxLease lease, int attempts, Exception exception, CancellationToken cancellationToken) {
        var now = _clock.GetUtcNow();

        await _store.FailLeaseAsync(
            lease.Key,
            _owner,
            exception,
            attempts,
            now + NextDelay(attempts),
            now,
            cancellationToken).ConfigureAwait(false);
    }

    private async Task ReleaseAsync(IReadOnlyList<OutboxLease> leases, int startIndex, CancellationToken cancellationToken) {
        for(var index = startIndex; index < leases.Count; index++) {
            try {
                await _store.ReleaseLeaseAsync(leases[index].Key, _owner, _clock.GetUtcNow(), cancellationToken).ConfigureAwait(false);
            }
            catch(Exception exception) {
                // The lease expires on its own; a failed release must not mask the real error.
                if(_logger is not null) {
                    _releaseFailed(_logger, exception);
                }
            }
        }
    }

    private TimeSpan NextDelay(int attempts) {
        var seconds = _relayOptions.InitialRetryDelay.TotalSeconds * Math.Pow(_relayOptions.BackoffMultiplier, attempts - 1);

        return TimeSpan.FromSeconds(Math.Min(seconds, _relayOptions.MaxRetryDelay.TotalSeconds));
    }

    private static OutboxRelayOptions Validate(OutboxRelayOptions options) {
        Guard.NotNull(options);

        if(options.BatchSize < 1) {
            throw new ArgumentOutOfRangeException(nameof(options), options.BatchSize, "BatchSize must be at least 1.");
        }

        if(options.LeaseDuration <= TimeSpan.Zero) {
            throw new ArgumentOutOfRangeException(nameof(options), options.LeaseDuration, "LeaseDuration must be greater than zero.");
        }

        if(options.MaxAttempts < 1) {
            throw new ArgumentOutOfRangeException(nameof(options), options.MaxAttempts, "MaxAttempts must be at least 1.");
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

        return options;
    }
}
