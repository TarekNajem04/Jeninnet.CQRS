//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//
namespace Jeninnet.CQRS.Sagas.Administration;

/// <summary>
/// Executes only the operations a saga machine explicitly declared. The action is claimed in the
/// durable progress record before any side effect, so concurrent operators cannot run the same
/// operation twice; terminal sagas, unknown actions, and already-claimed actions are rejected.
/// </summary>
/// <remarks>
/// Retry commands and notifications must still be idempotent: the action is claimed before the
/// dispatch, so a broker retry after a transport failure can repeat the declared message. The
/// operator action itself is not repeated. Compensation uses the existing per-step progress so a
/// failed action cannot replay an already compensated step.
/// </remarks>
internal sealed class SagaActionExecutor : ISagaActionExecutor {
    private readonly ISagaAdminCatalog _catalog;
    private readonly ISaga[] _machines;
    private readonly IServiceScopeFactory _scopes;
    private readonly IAdminAuditSink? _audit;
    private readonly TimeProvider _clock;

    public SagaActionExecutor(
        ISagaAdminCatalog catalog,
        IEnumerable<ISaga> machines,
        IServiceScopeFactory scopes,
        IAdminAuditSink? audit = null,
        TimeProvider? clock = null) {
        _catalog = catalog ?? throw new ArgumentNullException(nameof(catalog));
        _machines = machines?.ToArray() ?? throw new ArgumentNullException(nameof(machines));
        _scopes = scopes ?? throw new ArgumentNullException(nameof(scopes));
        _audit = audit;
        _clock = clock ?? TimeProvider.System;
    }

    /// <inheritdoc />
    public async Task<SagaActionExecutionResult> ExecuteAsync(
        string actor,
        string stateType,
        string sagaId,
        string action,
        CancellationToken cancellationToken = default) {
        Guard.NotNullOrWhiteSpace(actor);
        Guard.NotNullOrWhiteSpace(stateType);
        Guard.NotNullOrWhiteSpace(sagaId);
        Guard.NotNullOrWhiteSpace(action);

        var result = await ExecuteCoreAsync(stateType, sagaId, action, cancellationToken).ConfigureAwait(false);
        await AuditAsync(result, actor, stateType, cancellationToken).ConfigureAwait(false);

        return result;
    }

    private async Task<SagaActionExecutionResult> ExecuteCoreAsync(
        string stateType,
        string sagaId,
        string action,
        CancellationToken cancellationToken) {
        var canonical = _catalog.ResolveStateType(stateType);
        if(string.IsNullOrWhiteSpace(canonical)) {
            return Reject(sagaId, action, found: false, "Saga state type is unknown or ambiguous.");
        }

#if NETSTANDARD2_0 || NET462
        var canonicalName = canonical!;
#else
        var canonicalName = canonical;
#endif
        var machine = _machines.FirstOrDefault(candidate => Matches(candidate.StateType, canonicalName));
        if(machine is null) {
            return Reject(sagaId, action, found: false, "Saga machine is not registered.");
        }

        if(machine is not ISagaActionRuntime runtime || !runtime.TryGetAction(action, out var definition)) {
            return Reject(sagaId, action, found: false, $"Saga action '{action}' is not declared by the machine.");
        }

        using var scope = _scopes.CreateScope();
        var store = scope.ServiceProvider.GetRequiredService<ISagaStore>();

        try {
            var record = await store.LoadAsync(sagaId, machine.StateType, cancellationToken).ConfigureAwait(false);
            if(record is null) {
                return Reject(sagaId, action, found: false, "Saga was not found.");
            }

            if(machine.IsTerminal(record.State.CurrentState)) {
                return Reject(sagaId, action, found: true, "Saga is already terminal.");
            }

            if(definition.Info.AllowedState is { } allowedState &&
               !string.Equals(allowedState, record.State.CurrentState, StringComparison.Ordinal)) {
                return Reject(
                    sagaId,
                    action,
                    found: true,
                    $"Action '{action}' is only allowed in state '{allowedState}', not '{record.State.CurrentState}'.");
            }

            var progress = record.ProgressState;
            if(progress.Actions.Contains(action, StringComparer.Ordinal)) {
                return new SagaActionExecutionResult(
                    sagaId,
                    action,
                    Found: true,
                    Executed: false,
                    Duplicate: true,
                    Error: $"Action '{action}' was already claimed for this saga.");
            }

            var claimedActions = new HashSet<string>(progress.Actions, StringComparer.Ordinal) { action };
            var claimedProgress = new SagaProgress(progress.CompletedSteps, progress.CompensatedSteps, claimedActions);

            try {
                await store.SaveAsync(
                    sagaId,
                    machine.StateType,
                    record.State,
                    record.Version,
                    claimedProgress,
                    cancellationToken).ConfigureAwait(false);
            }
            catch(SagaConcurrencyException) {
                return new SagaActionExecutionResult(
                    sagaId,
                    action,
                    Found: true,
                    Executed: false,
                    Duplicate: true,
                    Error: $"Action '{action}' lost a concurrent claim on this saga.");
            }

            var version = record.Version + 1;

            switch(definition.Info.Kind) {
                case SagaOperationalActionKind.Terminate:
                    record.State.CurrentState = definition.Info.TargetState!;
                    await store.SaveAsync(
                        sagaId,
                        machine.StateType,
                        record.State,
                        version,
                        claimedProgress,
                        cancellationToken).ConfigureAwait(false);

                    return new SagaActionExecutionResult(sagaId, action, Found: true, Executed: true);

                case SagaOperationalActionKind.Compensate:
                    var compensated = await SagaDispatcher.RunCompensationsAsync(
                        (ISagaRuntime)machine,
                        store,
                        scope.ServiceProvider,
                        sagaId,
                        record.State,
                        claimedProgress,
                        version,
                        cancellationToken).ConfigureAwait(false);

                    record.State.CurrentState = definition.Info.TargetState!;
                    await store.SaveAsync(
                        sagaId,
                        machine.StateType,
                        record.State,
                        compensated.Version,
                        compensated.Progress,
                        cancellationToken).ConfigureAwait(false);

                    return new SagaActionExecutionResult(sagaId, action, Found: true, Executed: true);

                case SagaOperationalActionKind.Retry:
                    var broker = scope.ServiceProvider.GetRequiredService<ICqrsBroker>();
                    await definition.Dispatch!(broker, record.State, cancellationToken).ConfigureAwait(false);

                    return new SagaActionExecutionResult(sagaId, action, Found: true, Executed: true);

                default:
                    return Reject(sagaId, action, found: true, $"Action '{action}' has an unsupported kind.");
            }
        }
        catch(OperationCanceledException) when(cancellationToken.IsCancellationRequested) {
            throw;
        }
        catch(Exception error) {
            return new SagaActionExecutionResult(sagaId, action, Found: true, Executed: false, Error: error.Message);
        }
    }

    private async Task AuditAsync(
        SagaActionExecutionResult result,
        string actor,
        string stateType,
        CancellationToken cancellationToken) {
        if(_audit is null) {
            return;
        }

        var record = new AdminAuditRecord(
            _clock.GetUtcNow(),
            actor,
            "saga",
            $"action:{result.Action}",
            new AdminMessageFilter { Limit = 1 },
            result.Found ? 1 : 0,
            result.Executed ? 1 : 0,
            false,
            result.Executed,
            result.Error) {
            Target = $"{stateType}/{result.SagaId}",
        };

        try {
            await _audit.WriteAsync(record, cancellationToken).ConfigureAwait(false);
        }
        catch {
            // Audit must never mask the operation result.
        }
    }

    private static SagaActionExecutionResult Reject(string sagaId, string action, bool found, string error) =>
        new(sagaId, action, found, Executed: false, Error: error);

    private static bool Matches(Type stateType, string canonical) =>
        string.Equals(stateType.AssemblyQualifiedName, canonical, StringComparison.Ordinal) ||
        string.Equals(stateType.FullName, canonical, StringComparison.Ordinal) ||
        string.Equals(stateType.Name, canonical, StringComparison.Ordinal);
}
