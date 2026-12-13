//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//
namespace Jeninnet.CQRS.Sagas;

/// <summary>
/// A small, explicit long-running process manager. Derive, set the initial state, and declare
/// transitions with <see cref="Correlate{TMessage}"/>; the machine is a data table over
/// <typeparamref name="TState"/>, and <see cref="SagaDispatcher"/> is the loop.
/// </summary>
/// <remarks>
/// <para>
/// Configuration is lazy: <see cref="Configure"/> runs on first use (or when the hosted
/// dispatcher starts), so a machine may read constructor-injected fields safely.
/// </para>
/// <para>
/// The same event message type may appear in only one machine or transition; the dispatcher
/// validates duplicates at startup. A transition applies to a new saga only when declared with
/// <c>Initially()</c>; an out-of-order event simply has no matching row in the table and is
/// ignored without writing.
/// </para>
/// </remarks>
/// <typeparam name="TState">The persisted saga state type.</typeparam>
/// <typeparam name="TEvent">The machine's event identifier enum.</typeparam>
public abstract class SagaStateMachine<TState, TEvent> : ISaga, ISagaRuntime, ISagaOperationalActions, ISagaActionRuntime
    where TState : class, ISagaState, new()
    where TEvent : struct, Enum {
    private readonly Dictionary<Type, SagaEventDefinition> _events = [];
    private readonly Dictionary<string, SagaCompensation> _compensations = new(StringComparer.Ordinal);
    private readonly HashSet<string> _terminalStates = new(StringComparer.Ordinal);
    private readonly HashSet<string> _knownStates = new(StringComparer.Ordinal);
    private readonly List<SagaOperationalActionDefinition> _operationalActions = [];
    private readonly Dictionary<string, SagaOperationalActionDefinition> _operationalActionIndex = new(StringComparer.Ordinal);
    private readonly HashSet<Type> _timeoutEvents = [];
    private readonly Lock _sync = new();
    private bool _configured;
    private bool _configuring;
    private string _initialState = "Initial";
    private IReadOnlyCollection<Type> _handledMessageTypes = [];
    private IReadOnlyList<SagaOperationalActionInfo> _operationalActionInfos = [];
    private IReadOnlyList<SagaOperationalActionDefinition> _operationalActionDefinitions = [];

    /// <inheritdoc />
    public Type StateType => typeof(TState);

    /// <inheritdoc />
    public string InitialState => _initialState;

    /// <inheritdoc />
    public bool IsTerminal(string state) {
        EnsureConfigured();

        return !StringCompat.IsNullOrWhiteSpace(state) && _terminalStates.Contains(state);
    }

    /// <summary>Declares the machine's initial state and transition table.</summary>
    protected abstract void Configure();

    /// <summary>Sets the state assigned to a newly created saga.</summary>
    /// <param name="state">The initial state name.</param>
    protected void Initially(string state) {
        EnsureConfiguring();
        Guard.NotNullOrWhiteSpace(state);

        _initialState = state;
    }

    /// <summary>
    /// Declares a retry action that dispatches one void command built from the current state.
    /// Retry commands should be idempotent; the action is claimed before dispatch so duplicate
    /// operator requests are rejected.
    /// </summary>
    /// <typeparam name="TCommand">The command type.</typeparam>
    /// <param name="name">The stable operator-facing action name.</param>
    /// <param name="command">Builds the retry command from the current state.</param>
    /// <param name="allowedState">The only allowed source state, or <see langword="null"/> for any non-terminal state.</param>
    /// <param name="description">An optional operator-facing description.</param>
    protected void RetryAction<TCommand>(
        string name,
        Func<TState, TCommand> command,
        string? allowedState = null,
        string? description = null)
        where TCommand : class, ICommand {
        EnsureConfiguring();
        Guard.NotNull(command);

        AddAction(new SagaOperationalActionDefinition(
            new SagaOperationalActionInfo(name, SagaOperationalActionKind.Retry, AllowedState: allowedState, Description: description),
            (broker, state, cancellationToken) => broker.DispatchAsync(command((TState)state), cancellationToken)));
    }

    /// <summary>
    /// Declares a retry action that dispatches one result-producing command built from the current
    /// state. The result is discarded by the operator action.
    /// </summary>
    /// <typeparam name="TCommand">The command type.</typeparam>
    /// <typeparam name="TResult">The command result type.</typeparam>
    /// <param name="name">The stable operator-facing action name.</param>
    /// <param name="command">Builds the retry command from the current state.</param>
    /// <param name="allowedState">The only allowed source state, or <see langword="null"/> for any non-terminal state.</param>
    /// <param name="description">An optional operator-facing description.</param>
    protected void RetryAction<TCommand, TResult>(
        string name,
        Func<TState, TCommand> command,
        string? allowedState = null,
        string? description = null)
        where TCommand : class, ICommand<TResult> {
        EnsureConfiguring();
        Guard.NotNull(command);

        AddAction(new SagaOperationalActionDefinition(
            new SagaOperationalActionInfo(name, SagaOperationalActionKind.Retry, AllowedState: allowedState, Description: description),
            (broker, state, cancellationToken) => broker.DispatchAsync<TCommand, TResult>(command((TState)state), cancellationToken)));
    }

    /// <summary>
    /// Declares a retry action that publishes one notification built from the current state.
    /// </summary>
    /// <typeparam name="TNotification">The notification type.</typeparam>
    /// <param name="name">The stable operator-facing action name.</param>
    /// <param name="notification">Builds the retry notification from the current state.</param>
    /// <param name="allowedState">The only allowed source state, or <see langword="null"/> for any non-terminal state.</param>
    /// <param name="description">An optional operator-facing description.</param>
    protected void RetryNotificationAction<TNotification>(
        string name,
        Func<TState, TNotification> notification,
        string? allowedState = null,
        string? description = null)
        where TNotification : class, INotification {
        EnsureConfiguring();
        Guard.NotNull(notification);

        AddAction(new SagaOperationalActionDefinition(
            new SagaOperationalActionInfo(name, SagaOperationalActionKind.Retry, AllowedState: allowedState, Description: description),
            (broker, state, cancellationToken) => broker.PublishAsync(notification((TState)state), cancellationToken)));
    }

    /// <summary>
    /// Declares a terminate action that moves a non-terminal saga to an existing terminal state.
    /// </summary>
    /// <param name="name">The stable operator-facing action name.</param>
    /// <param name="targetState">The terminal state to write; it must already be declared by a completion or failure transition.</param>
    /// <param name="allowedState">The only allowed source state, or <see langword="null"/> for any non-terminal state.</param>
    /// <param name="description">An optional operator-facing description.</param>
    protected void TerminateAction(
        string name,
        string targetState,
        string? allowedState = null,
        string? description = null) {
        EnsureConfiguring();
        Guard.NotNullOrWhiteSpace(targetState);

        AddAction(new SagaOperationalActionDefinition(
            new SagaOperationalActionInfo(name, SagaOperationalActionKind.Terminate, targetState, allowedState, description)));
    }

    /// <summary>
    /// Declares a compensate action that runs the machine's declared compensation stack in
    /// reverse, then moves the saga to an existing terminal state.
    /// </summary>
    /// <param name="name">The stable operator-facing action name.</param>
    /// <param name="targetState">The terminal state to write after compensation.</param>
    /// <param name="allowedState">The only allowed source state, or <see langword="null"/> for any non-terminal state.</param>
    /// <param name="description">An optional operator-facing description.</param>
    protected void CompensateAction(
        string name,
        string targetState,
        string? allowedState = null,
        string? description = null) {
        EnsureConfiguring();
        Guard.NotNullOrWhiteSpace(targetState);

        AddAction(new SagaOperationalActionDefinition(
            new SagaOperationalActionInfo(name, SagaOperationalActionKind.Compensate, targetState, allowedState, description)));
    }

    private void AddAction(SagaOperationalActionDefinition definition) {
        Guard.NotNullOrWhiteSpace(definition.Info.Name);

        if(_operationalActionIndex.ContainsKey(definition.Info.Name)) {
            throw new InvalidOperationException(
                $"The saga machine '{GetType().Name}' declares the operational action '{definition.Info.Name}' more than once.");
        }

        _operationalActions.Add(definition);
        _operationalActionIndex.Add(definition.Info.Name, definition);
    }

    /// <summary>Declares a transition for <typeparamref name="TMessage"/>.</summary>
    /// <typeparam name="TMessage">The event message type.</typeparam>
    /// <param name="eventId">The machine's event identifier.</param>
    /// <param name="correlationId">Extracts the saga correlation id from the event.</param>
    /// <returns>The fluent transition builder.</returns>
    protected SagaEventBuilder<TState, TEvent, TMessage> Correlate<TMessage>(TEvent eventId, Func<TMessage, string> correlationId)
        where TMessage : class {
        EnsureConfiguring();
        Guard.NotNull(correlationId);

        var definition = new SagaEventDefinition<TState, TMessage>(eventId, correlationId);

        if(_events.ContainsKey(typeof(TMessage))) {
            throw new InvalidOperationException(
                $"The saga machine '{GetType().Name}' already correlates '{typeof(TMessage).FullName}'.");
        }

        _events.Add(typeof(TMessage), definition);

        return new SagaEventBuilder<TState, TEvent, TMessage>(definition);
    }

    void ISagaRuntime.EnsureConfigured() => EnsureConfigured();

    ISagaState ISagaRuntime.CreateState() => new TState { CurrentState = _initialState };

    IReadOnlyCollection<Type> ISagaRuntime.HandledMessageTypes => _handledMessageTypes;

    bool ISagaRuntime.IsTimeoutEvent(Type messageType) => _timeoutEvents.Contains(messageType);

    bool ISagaRuntime.TryGetEvent(Type messageType, out SagaEventDefinition definition) {
        if(_events.TryGetValue(messageType, out var found)) {
            definition = found;

            return true;
        }

        definition = null!;

        return false;
    }

    bool ISagaRuntime.TryGetCompensation(string stepId, out SagaCompensation compensation) =>
        _compensations.TryGetValue(stepId, out compensation!);

    IReadOnlyList<SagaOperationalActionInfo> ISagaOperationalActions.OperationalActions {
        get {
            EnsureConfigured();

            return _operationalActionInfos;
        }
    }

    IReadOnlyList<SagaOperationalActionDefinition> ISagaActionRuntime.ActionDefinitions {
        get {
            EnsureConfigured();

            return _operationalActionDefinitions;
        }
    }

    bool ISagaActionRuntime.TryGetAction(string name, out SagaOperationalActionDefinition definition) {
        EnsureConfigured();

        return _operationalActionIndex.TryGetValue(name, out definition!);
    }

    internal void EnsureConfigured() {
        lock(_sync) {
            if(_configured) {
                return;
            }

            _configuring = true;

            try {
                Configure();
                BuildIndexes();
                ValidateTransitions();
                ValidateOperationalActions();
                _handledMessageTypes = [.. _events.Keys];
                _operationalActionInfos = [.. _operationalActions.Select(static action => action.Info)];
                _operationalActionDefinitions = [.. _operationalActions];
                _configured = true;
            }
            catch {
                _events.Clear();
                _compensations.Clear();
                _terminalStates.Clear();
                _knownStates.Clear();
                _operationalActions.Clear();
                _operationalActionIndex.Clear();
                _timeoutEvents.Clear();
                _initialState = "Initial";
                _handledMessageTypes = [];
                _operationalActionInfos = [];
                _operationalActionDefinitions = [];
                throw;
            }
            finally {
                _configuring = false;
            }
        }
    }

    private void EnsureConfiguring() {
        if(!_configuring) {
            throw new InvalidOperationException(
                $"The saga machine '{GetType().Name}' must call Correlate/Initially/action declarations from Configure(), not from a constructor or dispatch path.");
        }
    }

    private void BuildIndexes() {
        _knownStates.Add(_initialState);

        foreach(var definition in _events.Values) {
            if(definition.SourceState is not null) {
                _knownStates.Add(definition.SourceState);
            }

            if(definition.TargetState is not null) {
                _knownStates.Add(definition.TargetState);
            }

            if((definition.IsCompletion || definition.IsFailure) && definition.TargetState is not null) {
                _terminalStates.Add(definition.TargetState);
            }

            _timeoutEvents.UnionWith(definition.TimeoutTypes);

            foreach(var compensation in definition.Compensations) {
                if(_compensations.ContainsKey(compensation.StepId)) {
                    throw new InvalidOperationException(
                        $"The saga machine '{GetType().Name}' declares the compensation step '{compensation.StepId}' more than once.");
                }

                _compensations.Add(compensation.StepId, compensation);
            }
        }
    }

    private void ValidateTransitions() {
        foreach(var definition in _events.Values) {
            if(!definition.RequiresNew && definition.SourceState is null) {
                throw new InvalidOperationException(
                    $"The saga transition for '{definition.MessageType.FullName}' must call Initially() or InState(...).");
            }

            if((definition.IsFailure || definition.IsCompletion) && definition.TargetState is null) {
                throw new InvalidOperationException(
                    $"The saga transition for '{definition.MessageType.FullName}' marks a terminal outcome but does not call TransitionTo(...).");
            }
        }
    }

    private void ValidateOperationalActions() {
        foreach(var info in _operationalActions.Select(static action => action.Info)) {
            if(info.AllowedState is not null && !_knownStates.Contains(info.AllowedState)) {
                throw new InvalidOperationException(
                    $"The saga machine '{GetType().Name}' declares action '{info.Name}' for unknown state '{info.AllowedState}'.");
            }

            if(info.Kind is not (SagaOperationalActionKind.Terminate or SagaOperationalActionKind.Compensate)) {
                continue;
            }

            if(info.TargetState is null || !_terminalStates.Contains(info.TargetState)) {
                throw new InvalidOperationException(
                    $"The saga machine '{GetType().Name}' action '{info.Name}' must target a declared terminal state.");
            }

            if(info.Kind is SagaOperationalActionKind.Compensate && _compensations.Count is 0) {
                throw new InvalidOperationException(
                    $"The saga machine '{GetType().Name}' action '{info.Name}' compensates, but the machine declares no compensation steps.");
            }
        }
    }
}
