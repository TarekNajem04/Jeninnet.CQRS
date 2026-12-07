//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//
namespace Jeninnet.CQRS.Sagas;

/// <summary>
/// Implemented by a saga machine that declares safe operator actions. The administration layer
/// only lists and executes these actions; it never invents a retry, terminate, or compensation.
/// </summary>
public interface ISagaOperationalActions {
    /// <summary>Gets the declared actions in declaration order.</summary>
    IReadOnlyList<SagaOperationalActionInfo> OperationalActions { get; }
}

/// <summary>One declared action plus its captured dispatch delegate, when it is a retry.</summary>
/// <param name="Info">The public action description.</param>
/// <param name="Dispatch">The retry operation, or <see langword="null"/> for state actions.</param>
internal sealed record SagaOperationalActionDefinition(
    SagaOperationalActionInfo Info,
    Func<ICqrsBroker, ISagaState, CancellationToken, Task>? Dispatch = null);

/// <summary>Internal runtime view the action executor uses after configuration.</summary>
internal interface ISagaActionRuntime {
    /// <summary>Gets the declared action definitions in declaration order.</summary>
    IReadOnlyList<SagaOperationalActionDefinition> ActionDefinitions { get; }

    /// <summary>Finds one declared action by its stable name.</summary>
    /// <param name="name">The action name.</param>
    /// <param name="definition">The definition, when found.</param>
    bool TryGetAction(string name, out SagaOperationalActionDefinition definition);
}
