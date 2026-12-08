//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//
namespace Jeninnet.CQRS.Sagas;

/// <summary>
/// Routes notifications into saga machines: correlate, load, apply the transition table, save
/// with optimistic concurrency, then dispatch follow-ups. No reflection is used; each machine
/// closes its event message types in its own configuration.
/// </summary>
/// <remarks>
/// The observer runs synchronously inside the notification publish. It creates a fresh DI scope
/// per attempt, so saga state, command handlers, and follow-up dispatch never share a stale
/// context. A version conflict reloads and re-evaluates the transition, bounded by
/// <see cref="SagaOptions.MaxConcurrencyRetries"/>. The state save and its outgoing effects are one
/// durable write when the store implements <see cref="ISagaEffectStore"/>; the immediate dispatch
/// is an optimization and the hosted pump recovers the crash window. Delivery remains
/// at-least-once, so effect handlers must be idempotent.
/// </remarks>
public sealed class SagaDispatcher : INotificationObserver {
    private static readonly Action<ILogger, string, string, Exception?> _effectDispatchFailed =
        LoggerMessage.Define<string, string>(LogLevel.Warning, new EventId(1, "SagaEffectImmediateDispatchFailed"), "The immediate dispatch of saga effect {Message} for state {StateType} failed; the durable pump will retry it.");

    private readonly IServiceScopeFactory _scopes;
    private readonly ISagaRuntime[] _machines;
    private readonly int _maxRetries;
    private readonly bool _dispatchEffectsImmediately;
    private readonly SagaMetrics _metrics;
    private readonly SagaObserverDispatcher? _observers;
    private readonly SagaEffectDispatcher? _effectDispatcher;
    private readonly ILogger<SagaDispatcher>? _logger;
    private readonly Lock _sync = new();
    private bool _configured;

    /// <summary>Initializes the dispatcher.</summary>
    /// <param name="scopes">Creates one scope per event attempt. Never <see langword="null"/>.</param>
    /// <param name="machines">Registered machines. Never <see langword="null"/>.</param>
    /// <param name="options">Retry and effect policy. Never <see langword="null"/>.</param>
    /// <param name="metrics">Saga instruments. Never <see langword="null"/>.</param>
    /// <param name="observers">Saga lifecycle observers; <see langword="null"/> when observation is not configured.</param>
    /// <param name="effectDispatcher">The durable effect pump used for the immediate attempt; optional for direct construction.</param>
    /// <param name="logger">Optional logger for immediate effect failures.</param>
    public SagaDispatcher(
        IServiceScopeFactory scopes,
        IEnumerable<ISaga> machines,
        IOptions<SagaOptions> options,
        SagaMetrics metrics,
        SagaObserverDispatcher? observers = null,
        SagaEffectDispatcher? effectDispatcher = null,
        ILogger<SagaDispatcher>? logger = null) {
        _scopes = scopes ?? throw new ArgumentNullException(nameof(scopes));
        _metrics = metrics ?? throw new ArgumentNullException(nameof(metrics));
        _observers = observers;
        _effectDispatcher = effectDispatcher;
        _logger = logger;

        _machines = (machines ?? throw new ArgumentNullException(nameof(machines)))
            .GroupBy(static machine => machine.GetType())
            .Select(static group => group.First())
            .Select(static machine => machine as ISagaRuntime ?? throw new InvalidOperationException(
                $"'{machine.GetType().FullName}' implements ISaga but does not derive from {typeof(SagaStateMachine<,>).Name}."))
            .ToArray();

        var configured = (options ?? throw new ArgumentNullException(nameof(options))).Value;
        var retries = configured.MaxConcurrencyRetries;

        if(retries < 0) {
            throw new ArgumentOutOfRangeException(nameof(options), retries, "MaxConcurrencyRetries must not be negative.");
        }

        _maxRetries = retries;
        _dispatchEffectsImmediately = configured.DispatchEffectsImmediately;
    }

    /// <summary>Configures every machine and rejects duplicate event ownership.</summary>
    /// <exception cref="InvalidOperationException">Two machines correlate the same event type.</exception>
    public void EnsureConfigured() {
        lock(_sync) {
            if(_configured) {
                return;
            }

            var owners = new Dictionary<Type, Type>();

            foreach(var machine in _machines) {
                machine.EnsureConfigured();

                foreach(var messageType in machine.HandledMessageTypes) {
                    if(owners.TryGetValue(messageType, out var existing)) {
                        throw new InvalidOperationException(
                            $"Saga event '{messageType.FullName}' is handled by both '{existing.Name}' and '{machine.GetType().Name}'.");
                    }

                    owners.Add(messageType, machine.GetType());
                }
            }

            _configured = true;
        }
    }

    /// <inheritdoc />
    public async Task OnPublishingAsync(object notification, Type notificationType, CancellationToken cancellationToken = default) =>
        await DispatchAsync(notification, notificationType, cancellationToken).ConfigureAwait(false);

    /// <summary>
    /// Resolves a serialized event type name against the configured machines without reflection.
    /// Used by <see cref="SagaTimeoutCommandHandler"/> after a restart.
    /// </summary>
    /// <param name="typeName">Assembly-qualified, full, or simple event type name.</param>
    public Type? ResolveEventType(string typeName) {
        Guard.NotNullOrWhiteSpace(typeName);
        EnsureConfigured();

        foreach(var machine in _machines) {
            foreach(var candidate in machine.HandledMessageTypes) { // NOSONAR: Explicit loop is clearer and faster than a LINQ pipeline here.
                if(string.Equals(candidate.AssemblyQualifiedName, typeName, StringComparison.Ordinal) ||
                   string.Equals(candidate.FullName, typeName, StringComparison.Ordinal) ||
                   string.Equals(candidate.Name, typeName, StringComparison.Ordinal)) {
                    return candidate;
                }
            }
        }

        return null;
    }

    /// <summary>
    /// Dispatches one event. Returns <see langword="null"/> when no machine owns the message type;
    /// returns an ignored result when the correlation id is unknown for a non-initial event or the
    /// current state has no matching transition.
    /// </summary>
    /// <param name="message">The event message.</param>
    /// <param name="messageType">The runtime event type.</param>
    /// <param name="cancellationToken">Cancels the read, save, and follow-ups.</param>
    public async Task<SagaDispatchResult?> DispatchAsync(object message, Type messageType, CancellationToken cancellationToken = default) { // NOSONAR: Complexity is inherent to this state machine/pipeline and is covered by tests.
        Guard.NotNull(message);
        Guard.NotNull(messageType);
        EnsureConfigured();

        using var activity = SagaDiagnosticNames.ActivitySource.StartActivity(SagaDiagnosticNames.StepActivity);
        activity?.SetTag(SagaDiagnosticNames.MessageTag, messageType.Name);

        ISagaRuntime? machine = null;
        SagaEventDefinition? definition = null;

        foreach(var candidate in _machines) {
            if(candidate.TryGetEvent(messageType, out var found)) {
                machine = candidate;
                definition = found;
                break;
            }
        }

        if(machine is null || definition is null) {
            activity?.SetTag(SagaDiagnosticNames.OutcomeTag, "not-handled");

            return null;
        }

        activity?.SetTag(SagaDiagnosticNames.StateTypeTag, machine.StateType.Name);

        var sagaId = definition.Correlate(message);

        if(StringCompat.IsNullOrWhiteSpace(sagaId)) {
            throw new SagaCorrelationException(messageType);
        }

        activity?.SetTag(SagaDiagnosticNames.SagaIdTag, sagaId);

        var isTimeout = machine.IsTimeoutEvent(messageType);
        var observation = new SagaObservationContext(sagaId, machine.StateType, messageType) {
            IsTimeout = isTimeout,
        };
        await ObserveEventAsync(observation, cancellationToken).ConfigureAwait(false);
        SagaConcurrencyException? lastConflict = null;
        SagaObservationContext? lastObservation = null;

        try {
            for(var attempt = 0; attempt <= _maxRetries; attempt++) {
                using var scope = _scopes.CreateScope();
                var store = scope.ServiceProvider.GetRequiredService<ISagaStore>();
                var record = await store.LoadAsync(sagaId, machine.StateType, cancellationToken).ConfigureAwait(false);
                var previousState = record?.State.CurrentState;
                var previousVersion = record?.Version;

                ISagaState state;
                long expectedVersion;
                SagaDispatchStatus status;
                SagaProgress progress;

                if(record is null) {
                    if(!definition.RequiresNew) {
                        activity?.SetTag(SagaDiagnosticNames.OutcomeTag, "ignored");
                        activity?.SetTag(SagaDiagnosticNames.StateTag, string.Empty);

                        var ignored = new SagaDispatchResult(sagaId, SagaDispatchStatus.Ignored, string.Empty, [], []);
                        await ObserveTransitionAsync(observation with {
                            State = ignored.State,
                            Status = ignored.Status,
                            PreviousState = previousState,
                            Version = previousVersion,
                            CompensatedSteps = [],
                        }, cancellationToken).ConfigureAwait(false);

                        return ignored;
                    }

                    state = machine.CreateState();
                    expectedVersion = 0;
                    status = SagaDispatchStatus.Created;
                    progress = SagaProgress.Empty;
                } else {
                    if(!definition.Matches(record.State.CurrentState, isNew: false)) {
                        activity?.SetTag(SagaDiagnosticNames.OutcomeTag, "ignored");
                        activity?.SetTag(SagaDiagnosticNames.StateTag, record.State.CurrentState);

                        var ignored = new SagaDispatchResult(sagaId, SagaDispatchStatus.Ignored, record.State.CurrentState, [], []);
                        await ObserveTransitionAsync(observation with {
                            State = ignored.State,
                            Status = ignored.Status,
                            PreviousState = previousState,
                            Version = previousVersion,
                            CompensatedSteps = [],
                        }, cancellationToken).ConfigureAwait(false);

                        return ignored;
                    }

                    state = record.State;
                    expectedVersion = record.Version;
                    status = SagaDispatchStatus.Transitioned;
                    progress = record.ProgressState;
                }

                IReadOnlyList<string> compensatedSteps = [];
                if(definition.IsFailure) {
                    (progress, expectedVersion, compensatedSteps) = await RunCompensationsAsync(
                        machine,
                        store,
                        scope.ServiceProvider,
                        sagaId,
                        state,
                        progress,
                        expectedVersion,
                        cancellationToken).ConfigureAwait(false);
                }

                lastObservation = observation with {
                    State = state.CurrentState,
                    PreviousState = previousState,
                    Version = expectedVersion,
                    CompensatedSteps = compensatedSteps,
                };

                definition.ApplyEffects(state, message);

                if(definition.TargetState is not null) {
                    state.CurrentState = definition.TargetState;
                }

                if(!definition.IsFailure) {
                    progress = AddCompletedSteps(progress, definition);
                }

                var followUps = new List<SagaEffect>();
                definition.CollectFollowUps(state, message, followUps);
                var schedules = new List<SagaEffect>();
                definition.CollectSchedules(state, message, schedules);
                var effects = new List<SagaEffect>(followUps.Count + schedules.Count);
                effects.AddRange(followUps);
                effects.AddRange(schedules);

                var effectStore = store as ISagaEffectStore;
                var useEffectStore = effectStore is not null && _effectDispatcher is not null;
                IReadOnlyList<string> effectKeys = [];

                try {
                    if(!useEffectStore) {
                        await store.SaveAsync(sagaId, machine.StateType, state, expectedVersion, progress, cancellationToken).ConfigureAwait(false);
                    } else {
                        effectKeys = await effectStore!.SaveWithEffectsAsync(
                            sagaId,
                            machine.StateType,
                            state,
                            expectedVersion,
                            progress,
                            effects,
                            cancellationToken).ConfigureAwait(false);
                    }
                }
                catch(SagaConcurrencyException exception) when(attempt < _maxRetries) {
                    lastConflict = exception;

                    continue;
                }

                lastObservation = lastObservation with {
                    State = state.CurrentState,
                    Status = status,
                    Version = expectedVersion + 1,
                };

                if(definition.IsCompletion) {
                    _metrics.RecordCompleted(machine.StateType, state.CurrentState);
                }

                if(definition.IsFailure) {
                    _metrics.RecordFaulted(machine.StateType, state.CurrentState);
                }

                activity?.SetTag(SagaDiagnosticNames.StateTag, state.CurrentState);
                activity?.SetTag(SagaDiagnosticNames.OutcomeTag, status is SagaDispatchStatus.Created ? "created" : "transitioned");

                var published = new List<Type>(followUps.Count);
                var scheduled = new List<Type>(schedules.Count);

                foreach(var effect in followUps) {
                    published.Add(effect.MessageType);
                }

                foreach(var effect in schedules) {
                    scheduled.Add(effect.MessageType);
                }

                if(useEffectStore) {
                    await DispatchCommittedEffectsAsync(effectKeys, followUps, scope.ServiceProvider, machine, cancellationToken).ConfigureAwait(false);
                } else {
                    // Custom store without the effect seam: preserve the historical behavior and
                    // dispatch after the successful save. A failure here is visible to the caller.
                    foreach(var effect in followUps) {
                        await SagaEffectExecutor.DispatchAsync(effect, scope.ServiceProvider, cancellationToken).ConfigureAwait(false);
                    }

                    foreach(var effect in schedules) {
                        await SagaEffectExecutor.DeferAsync(effect, scope.ServiceProvider, effect.Delay, cancellationToken).ConfigureAwait(false);
                    }
                }

                var result = new SagaDispatchResult(
                    sagaId,
                    status,
                    state.CurrentState,
                    published,
                    scheduled);
                await ObserveTransitionAsync(lastObservation, cancellationToken).ConfigureAwait(false);

                return result;
            }

            throw lastConflict ?? new SagaConcurrencyException(sagaId, machine.StateType, -1, -1);
        }
        catch(OperationCanceledException) when(cancellationToken.IsCancellationRequested) {
            throw;
        }
        catch(Exception error) {
            await ObserveFaultAsync(lastObservation ?? observation, error, CancellationToken.None).ConfigureAwait(false);

            throw;
        }
    }

    private async Task DispatchCommittedEffectsAsync(
        IReadOnlyList<string> keys,
        List<SagaEffect> followUps,
        IServiceProvider scopeProvider,
        ISagaRuntime machine,
        CancellationToken cancellationToken) {
        if(!_dispatchEffectsImmediately) {
            return;
        }

        if(_effectDispatcher is null) {
            // Should not happen when the DI registration is used; direct construction without the
            // pump keeps the historical latency and lets the caller observe a dispatch failure.
            foreach(var effect in followUps) {
                await SagaEffectExecutor.DispatchAsync(effect, scopeProvider, cancellationToken).ConfigureAwait(false);
            }

            return;
        }

        for(var index = 0; index < followUps.Count && index < keys.Count; index++) {
            try {
                await _effectDispatcher.DispatchKeyAsync(keys[index], cancellationToken).ConfigureAwait(false);
            }
            catch(OperationCanceledException) when(cancellationToken.IsCancellationRequested) {
                throw;
            }
            catch(Exception exception) {
                // The row is durable and the pump retries it; the event itself already committed.
                if(_logger is not null) {
                    _effectDispatchFailed(_logger, followUps[index].MessageType.FullName ?? followUps[index].MessageType.Name, machine.StateType.Name, exception);
                }
            }
        }
    }

    private Task ObserveEventAsync(SagaObservationContext context, CancellationToken cancellationToken) =>
        _observers is null ? Task.CompletedTask : _observers.OnEventAsync(context, cancellationToken);

    private Task ObserveTransitionAsync(SagaObservationContext context, CancellationToken cancellationToken) =>
        _observers is null ? Task.CompletedTask : _observers.OnTransitionAsync(context, cancellationToken);

    private Task ObserveFaultAsync(SagaObservationContext context, Exception error, CancellationToken cancellationToken) =>
        _observers is null ? Task.CompletedTask : _observers.OnFaultAsync(context, error, cancellationToken);

    internal static async Task<(SagaProgress Progress, long Version, IReadOnlyList<string> Compensated)> RunCompensationsAsync( // NOSONAR: Public options/records intentionally group related settings; splitting would fragment the API.
        ISagaRuntime machine,
        ISagaStore store,
        IServiceProvider scopeProvider,
        string sagaId,
        ISagaState state,
        SagaProgress progress,
        long version,
        CancellationToken cancellationToken) {
        var compensated = new HashSet<string>(progress.CompensatedSteps, StringComparer.Ordinal);
        var newlyCompensated = new List<string>();
        ICqrsBroker? broker = null;

        for(var index = progress.CompletedSteps.Count - 1; index >= 0; index--) {
            var stepId = progress.CompletedSteps[index];

            if(compensated.Contains(stepId)) {
                continue;
            }

            if(!machine.TryGetCompensation(stepId, out var compensation)) {
                throw new InvalidOperationException(
                    $"The saga machine '{machine.StateType.Name}' has no compensation for completed step '{stepId}'.");
            }

            broker ??= scopeProvider.GetRequiredService<ICqrsBroker>();
            var step = compensation.CreateStep(state);
            await step.Dispatch(broker, cancellationToken).ConfigureAwait(false);

            compensated.Add(stepId);
            newlyCompensated.Add(stepId);
            progress = new SagaProgress(progress.CompletedSteps, compensated, progress.ExecutedActions);
            await store.SaveAsync(sagaId, machine.StateType, state, version, progress, cancellationToken).ConfigureAwait(false);
            version++;
        }

        return (progress, version, newlyCompensated);
    }

    private static SagaProgress AddCompletedSteps(SagaProgress progress, SagaEventDefinition definition) {
        if(definition.Compensations.Count is 0) {
            return progress;
        }

        var completed = new List<string>(progress.CompletedSteps);

        foreach(var compensation in definition.Compensations) { // NOSONAR: Explicit loop is clearer and faster than a LINQ pipeline here.
            if(!completed.Contains(compensation.StepId, StringComparer.Ordinal)) {
                completed.Add(compensation.StepId);
            }
        }

        return new SagaProgress(completed, progress.CompensatedSteps, progress.ExecutedActions);
    }
}

/// <summary>Validates saga configuration at host startup before the first event.</summary>
internal sealed class SagaDispatcherHostedService(SagaDispatcher dispatcher) : IHostedService {
    private readonly SagaDispatcher _dispatcher = dispatcher ?? throw new ArgumentNullException(nameof(dispatcher));

    /// <inheritdoc />
    public Task StartAsync(CancellationToken cancellationToken) {
        _dispatcher.EnsureConfigured();

        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
