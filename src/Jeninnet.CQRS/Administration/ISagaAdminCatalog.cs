//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//

namespace Jeninnet.CQRS.Administration;

/// <summary>
/// Read-only description of the configured saga machines. Implemented by the saga package so the
/// administration layer can classify terminal rows and resolve the state type used by the stores
/// without taking a dependency on the saga runtime.
/// </summary>
public interface ISagaAdminCatalog {
    /// <summary>
    /// Returns whether <paramref name="state"/> is terminal for the machine identified by
    /// <paramref name="stateType"/>. Unknown machines or states return <see langword="false"/>.
    /// </summary>
    /// <param name="stateType">Assembly-qualified, full, or simple state type name.</param>
    /// <param name="state">The current state name.</param>
    bool IsTerminal(string stateType, string state);

    /// <summary>
    /// Resolves a state type name to the assembly-qualified name used by the stores. Returns
    /// <see langword="null"/> when the name is unknown or ambiguous between machines.
    /// </summary>
    /// <param name="stateType">Assembly-qualified, full, or simple state type name.</param>
    string? ResolveStateType(string stateType);

    /// <summary>
    /// Lists the operations the machine explicitly declared. Unknown or ambiguous machines return
    /// an empty list rather than inventing a generic action.
    /// </summary>
    /// <param name="stateType">Assembly-qualified, full, or simple state type name.</param>
    IReadOnlyList<SagaOperationalActionInfo> GetActions(string stateType);
}
