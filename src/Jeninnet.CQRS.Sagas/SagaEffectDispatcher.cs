//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//
namespace Jeninnet.CQRS.Sagas;

/// <summary>
/// Hosted pump for durable saga effects. It leases committed effect rows and executes them through
/// the broker or the deferred scheduler with exponential backoff. Delivery is at-least-once: a
/// crash after execution but before completion replays the effect, so follow-up handlers must be
/// idempotent.
/// </summary>
/// <remarks>
/// The pump is the safety net for the window between the atomic saga save and the immediate
/// dispatch attempt. A row that exhausts <see cref="SagaOptions.EffectMaxAttempts"/> is kept with
/// its last error and marked terminal; it is never silently deleted. Operationally, inspect the
/// saga effect table and the Critical log entry to reconcile it.
/// </remarks>
public sealed class SagaEffectDispatcher : BackgroundService {
    private static readonly Action<ILogger, string, string, Exception?> _effectFailed =
        LoggerMessage.Define<string, string>(LogLevel.Warning, new EventId(1, "SagaEffectFailed"), "Saga effect {Message} for state {StateType} failed; it will be retried.");
    private static readonly Action<ILogger, string, string, Exception?> _effectTerminal =
        LoggerMessage.Define<string, string>(LogLevel.Critical, new EventId(2, "SagaEffectTerminal"), "Saga effect {Message} for state {StateType} exhausted its attempts and is marked terminal. Inspect the saga effect table.");
    private static readonly Action<ILogger, Exception?> _loopFailed =
        LoggerMessage.Define(LogLevel.Warning, new EventId(3, "SagaEffectLoopFailed"), "The saga effect pump failed; the next tick retries.");
    private static readonly Action<ILogger, Exception?> _releaseFailed =
        LoggerMessage.Define(LogLevel.Warning, new EventId(4, "SagaEffectReleaseFailed"), "Saga effect lease release failed; the lease expires on its own.");

    private readonly ISagaEffectStore _store;
    private readonly IServiceScopeFactory _scopes;
    private readonly SagaOptions _options;
    private readonly TimeProvider _clock;
    private readonly SagaMetrics _metrics;
    private readonly SagaObserverDispatcher? _observers;
    private readonly TenantAccessor? _tenant;
    private readonly ILogger<SagaEffectDispatcher>? _logger;
    private readonly string _owner = $"saga-effects-{Guid.NewGuid():N}";

    /// <summary>Initializes the effect pump.</summary>
    /// <param name="store">The durable effect store. Never <see langword="null"/>.</param>
    /// <param name="scopes">Creates one scope per effect attempt. Never <see langword="null"/>.</param>
    /// <param name="options">Batch, lease, and retry options. Never <see langword="null"/>.</param>
    /// <param name="clock">The clock used for leases and backoff. Never <see langword="null"/>.</param>
    /// <param name="metrics">The saga instruments. Never <see langword="null"/>.</param>
    /// <param name="observers">Saga lifecycle observers; <see langword="null"/> when observation is not configured.</param>
    /// <param name="tenant">The ambient tenant adapter; <see langword="null"/> without tenancy.</param>
    /// <param name="logger">Optional logger for effect failures.</param>
    /// <exception cref="ArgumentOutOfRangeException">An option is outside its documented range.</exception>
    public SagaEffectDispatcher(
        ISagaEffectStore store,
        IServiceScopeFactory scopes,
        IOptions<SagaOptions> options,
        TimeProvider clock,
        SagaMetrics metrics,
        SagaObserverDispatcher? observers = null,
        TenantAccessor? tenant = null,
        ILogger<SagaEffectDispatcher>? logger = null) {
        _store = store ?? throw new ArgumentNullException(nameof(store));
        _scopes = scopes ?? throw new ArgumentNullException(nameof(scopes));
        _options = Validate((options ?? throw new ArgumentNullException(nameof(options))).Value);
        _clock = clock ?? throw new ArgumentNullException(nameof(clock));
        _metrics = metrics ?? throw new ArgumentNullException(nameof(metrics));
        _observers = observers;
        _tenant = tenant;
        _logger = logger;
    }

    /// <summary>Executes one leased batch and returns the number of effects completed or deferred.</summary>
    /// <param name="cancellationToken">Stops the pass between effects.</param>
    public async Task<int> DispatchPendingAsync(CancellationToken cancellationToken = default) {
        var leases = await _store.LeaseEffectsAsync(
            _owner,
            _options.EffectBatchSize,
            _options.EffectLeaseDuration,
            _clock.GetUtcNow(),
            cancellationToken).ConfigureAwait(false);
        var completed = 0;

        for(var index = 0; index < leases.Count; index++) {
            if(cancellationToken.IsCancellationRequested) {
                await ReleaseAsync(leases, index, CancellationToken.None).ConfigureAwait(false);
                cancellationToken.ThrowIfCancellationRequested();
            }

            if(await ProcessAsync(leases[index], cancellationToken).ConfigureAwait(false)) {
                completed++;
            }
        }

        return completed;
    }

    /// <summary>
    /// Attempts one effect immediately after its transition committed. Returns
    /// <see langword="false"/> when the row is not claimable or the attempt failed; the pump will
    /// retry it later.
    /// </summary>
    /// <param name="key">The durable effect key.</param>
    /// <param name="cancellationToken">Cancels the lease and execution.</param>
    public async Task<bool> DispatchKeyAsync(string key, CancellationToken cancellationToken = default) {
        Guard.NotNullOrWhiteSpace(key);

        var lease = await _store.LeaseEffectAsync(
            key,
            _owner,
            _options.EffectLeaseDuration,
            _clock.GetUtcNow(),
            cancellationToken).ConfigureAwait(false);

        return lease is not null && await ProcessAsync(lease, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    protected override async Task ExecuteAsync(CancellationToken stoppingToken) {
        while(!stoppingToken.IsCancellationRequested) {
            try {
                await DispatchPendingAsync(stoppingToken).ConfigureAwait(false);
            }
            catch(OperationCanceledException) when(stoppingToken.IsCancellationRequested) {
                return;
            }
            catch(Exception exception) {
                // A store outage must not kill the host; the next tick retries.
                if(_logger is not null) {
                    _loopFailed(_logger, exception);
                }
            }

            try {
                await _clock.DelayAsync(_options.EffectPollInterval, stoppingToken).ConfigureAwait(false);
            }
            catch(OperationCanceledException) when(stoppingToken.IsCancellationRequested) {
                return;
            }
        }
    }

    private async Task<bool> ProcessAsync(SagaEffectLease lease, CancellationToken cancellationToken) {
        var messageName = lease.Effect?.MessageType.FullName ?? "unreadable-effect";

        try {
            if(lease.Effect is null) {
                throw new InvalidOperationException(lease.RebuildError ?? "The saga effect could not be rebuilt.");
            }

            using var tenantScope = _tenant?.EnterScope(lease.TenantId);
            using var scope = _scopes.CreateScope();

            if(lease.Effect.IsScheduled) {
                // The effect row owns the due time; the deferred scheduler receives zero so the
                // existing timeout/deferred pipeline executes it on its next pump pass.
                await SagaEffectExecutor.DeferAsync(lease.Effect, scope.ServiceProvider, TimeSpan.Zero, cancellationToken).ConfigureAwait(false);
            } else {
                await SagaEffectExecutor.DispatchAsync(lease.Effect, scope.ServiceProvider, cancellationToken).ConfigureAwait(false);
            }

            await _store.CompleteEffectAsync(lease.Key, _owner, _clock.GetUtcNow(), cancellationToken).ConfigureAwait(false);
            _metrics.RecordEffectDispatched(lease.StateTypeName, messageName);

            return true;
        }
        catch(OperationCanceledException) when(cancellationToken.IsCancellationRequested) {
            await _store.ReleaseEffectAsync(lease.Key, _owner, _clock.GetUtcNow(), CancellationToken.None).ConfigureAwait(false);

            throw;
        }
        catch(Exception exception) {
            var attempts = lease.Attempts + 1;
            var terminal = attempts >= _options.EffectMaxAttempts;
            var now = _clock.GetUtcNow();
            var nextAttempt = terminal ? now : now + NextDelay(attempts);

            await _store.FailEffectAsync(
                lease.Key,
                _owner,
                exception,
                attempts,
                nextAttempt,
                now,
                terminal,
                cancellationToken).ConfigureAwait(false);
            _metrics.RecordEffectFailed(lease.StateTypeName, messageName, terminal);

            if(_logger is not null) {
                if(terminal) {
                    _effectTerminal(_logger, messageName, lease.StateTypeName, exception);
                } else {
                    _effectFailed(_logger, messageName, lease.StateTypeName, exception);
                }
            }

            await ObserveFaultAsync(lease, exception, CancellationToken.None).ConfigureAwait(false);

            return false;
        }
    }

    private async Task ObserveFaultAsync(SagaEffectLease lease, Exception error, CancellationToken cancellationToken) {
        if(_observers is null) {
            await Task.CompletedTask;
            return;
        }

        var stateType = Type.GetType(lease.StateTypeName, throwOnError: false);

        if(stateType is null) {
            await Task.CompletedTask;
            return;
        }

        var context = new SagaObservationContext(
            lease.SagaId,
            stateType,
            lease.Effect?.MessageType ?? typeof(SagaEffect),
            Status: SagaDispatchStatus.Transitioned);

        using var tenantScope = _tenant?.EnterScope(lease.TenantId);

        await _observers.OnFaultAsync(context, error, cancellationToken);
    }

    private async Task ReleaseAsync(IReadOnlyList<SagaEffectLease> leases, int startIndex, CancellationToken cancellationToken) {
        for(var index = startIndex; index < leases.Count; index++) {
            try {
                await _store.ReleaseEffectAsync(leases[index].Key, _owner, _clock.GetUtcNow(), cancellationToken).ConfigureAwait(false);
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
        var seconds = _options.EffectInitialRetryDelay.TotalSeconds * Math.Pow(_options.EffectBackoffMultiplier, attempts - 1);

        return TimeSpan.FromSeconds(Math.Min(seconds, _options.EffectMaxRetryDelay.TotalSeconds));
    }

    private static SagaOptions Validate(SagaOptions options) {
        Guard.NotNull(options);

        if(options.EffectBatchSize < 1) {
            throw new ArgumentOutOfRangeException(nameof(options), options.EffectBatchSize, "EffectBatchSize must be at least 1.");
        }

        if(options.EffectPollInterval <= TimeSpan.Zero) {
            throw new ArgumentOutOfRangeException(nameof(options), options.EffectPollInterval, "EffectPollInterval must be greater than zero.");
        }

        if(options.EffectLeaseDuration <= TimeSpan.Zero) {
            throw new ArgumentOutOfRangeException(nameof(options), options.EffectLeaseDuration, "EffectLeaseDuration must be greater than zero.");
        }

        if(options.EffectMaxAttempts < 1) {
            throw new ArgumentOutOfRangeException(nameof(options), options.EffectMaxAttempts, "EffectMaxAttempts must be at least 1.");
        }

        if(options.EffectInitialRetryDelay <= TimeSpan.Zero) {
            throw new ArgumentOutOfRangeException(nameof(options), options.EffectInitialRetryDelay, "EffectInitialRetryDelay must be greater than zero.");
        }

        if(options.EffectMaxRetryDelay < options.EffectInitialRetryDelay) {
            throw new ArgumentOutOfRangeException(nameof(options), options.EffectMaxRetryDelay, "EffectMaxRetryDelay must be at least EffectInitialRetryDelay.");
        }

        if(options.EffectBackoffMultiplier < 1) {
            throw new ArgumentOutOfRangeException(nameof(options), options.EffectBackoffMultiplier, "EffectBackoffMultiplier must be at least 1.");
        }

        return options;
    }
}

/// <summary>Starts and stops the saga effect pump with the host lifetime.</summary>
internal sealed class SagaEffectHostedService(SagaEffectDispatcher dispatcher) : IHostedService {
    private readonly SagaEffectDispatcher _dispatcher = dispatcher ?? throw new ArgumentNullException(nameof(dispatcher));

    /// <inheritdoc />
    public Task StartAsync(CancellationToken cancellationToken) => _dispatcher.StartAsync(cancellationToken);

    /// <inheritdoc />
    public Task StopAsync(CancellationToken cancellationToken) => _dispatcher.StopAsync(cancellationToken);
}
