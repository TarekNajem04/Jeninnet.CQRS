//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//

namespace Jeninnet.CQRS.Sagas.Administration;

/// <summary>
/// Resolves configured saga machines by assembly-qualified, full, or simple state type name. A
/// simple name shared by two machines is treated as ambiguous and is not resolved.
/// </summary>
public sealed class SagaAdminCatalog : ISagaAdminCatalog {
    private readonly Dictionary<string, ISaga> _machines = new(StringComparer.Ordinal);
    private readonly HashSet<string> _ambiguous = new(StringComparer.Ordinal);

    /// <summary>Initializes the catalog from the registered machines.</summary>
    /// <param name="machines">Configured machines. Duplicate registrations of one machine type are collapsed.</param>
    public SagaAdminCatalog(IEnumerable<ISaga> machines) {
        Guard.NotNull(machines);

        foreach(var machine in machines.GroupBy(static item => item.GetType()).Select(static group => group.First())) {
            Register(machine, machine.StateType.AssemblyQualifiedName);
            Register(machine, machine.StateType.FullName);
            Register(machine, machine.StateType.Name);
        }
    }

    /// <inheritdoc />
    public bool IsTerminal(string stateType, string state) =>
        TryResolve(stateType, out var machine) && machine.IsTerminal(state);

    /// <inheritdoc />
    public string? ResolveStateType(string stateType) =>
        TryResolve(stateType, out var machine)
            ? machine.StateType.AssemblyQualifiedName ?? machine.StateType.FullName ?? machine.StateType.Name
            : null;

    /// <inheritdoc />
    public IReadOnlyList<SagaOperationalActionInfo> GetActions(string stateType) =>
        TryResolve(stateType, out var machine) && machine is ISagaOperationalActions actions
            ? actions.OperationalActions
            : [];

    private void Register(ISaga machine, string? name) {
        if(string.IsNullOrWhiteSpace(name)) {
            return;
        }

#if NETSTANDARD2_0 || NET462
        var key = name!;
#else
        var key = name;
#endif
        if(_ambiguous.Contains(key)) {
            return;
        }

        if(_machines.TryGetValue(key, out var existing) && existing.GetType() != machine.GetType()) {
            _ambiguous.Add(key);
            _machines.Remove(key);

            return;
        }

        _machines[key] = machine;
    }

    private bool TryResolve(string stateType, out ISaga machine) {
        if(!string.IsNullOrWhiteSpace(stateType) && _machines.TryGetValue(stateType, out machine!)) {
            return true;
        }

        machine = null!;

        return false;
    }
}
