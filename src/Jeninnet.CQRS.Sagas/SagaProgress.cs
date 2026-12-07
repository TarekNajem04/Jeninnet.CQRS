//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//
namespace Jeninnet.CQRS.Sagas;

/// <summary>Durable progress beside the saga state: which compensable steps completed, which
/// compensations already ran, and which operator actions were claimed. Keeping it separate from
/// the user's state type lets restart resume a partially compensated saga without replaying
/// completed undo commands or a claimed operator action.</summary>
/// <param name="CompletedSteps">Compensable step ids in the order they completed.</param>
/// <param name="CompensatedSteps">Step ids whose compensation already ran.</param>
/// <param name="ExecutedActions">
/// Operator action names already claimed for this saga; <see langword="null"/> is the legacy
/// empty value for rows written before actions shipped.
/// </param>
public sealed record SagaProgress(
    IReadOnlyList<string> CompletedSteps,
    IReadOnlyCollection<string> CompensatedSteps,
    IReadOnlyCollection<string>? ExecutedActions = null) {
    /// <summary>Gets the empty progress used by new sagas and stores without a progress column.</summary>
    public static SagaProgress Empty { get; } = new([], new HashSet<string>(StringComparer.Ordinal), new HashSet<string>(StringComparer.Ordinal));

    /// <summary>Gets the claimed operator actions with the legacy empty fallback applied.</summary>
    public IReadOnlyCollection<string> Actions => ExecutedActions ?? new HashSet<string>(StringComparer.Ordinal);
}

/// <summary>A lightweight saga row view for health checks and metrics.</summary>
/// <param name="SagaId">The correlation id.</param>
/// <param name="StateType">The concrete state type.</param>
/// <param name="CurrentState">The persisted state name.</param>
/// <param name="UpdatedAtUtc">When the row last changed.</param>
public sealed record SagaSnapshot(string SagaId, Type StateType, string CurrentState, DateTimeOffset UpdatedAtUtc);
