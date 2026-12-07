//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//
namespace Jeninnet.CQRS.Testing;

/// <summary>
/// A deterministic fault sequence for <see cref="FaultInjectingTransport"/>. Each send or publish
/// consumes the next action; when the sequence is exhausted, delivery passes through unchanged.
/// </summary>
public sealed class FaultInjectionPlan {
    private readonly FaultInjectionAction[] _actions;

    /// <summary>Initializes a fault sequence.</summary>
    /// <param name="actions">The actions to apply, in order.</param>
    public FaultInjectionPlan(params FaultInjectionAction[] actions) {
        _actions = actions is null ? throw new ArgumentNullException(nameof(actions)) : [.. actions];

        foreach(var action in _actions) {
#if NET5_0_OR_GREATER
            if(!Enum.IsDefined(action)) {
#else
            if(!Enum.IsDefined(typeof(FaultInjectionAction), action)) {
#endif
                throw new ArgumentOutOfRangeException(nameof(actions), action, "Unknown fault-injection action.");
            }
        }
    }

    /// <summary>Gets the configured actions.</summary>
    public IReadOnlyList<FaultInjectionAction> Actions => _actions;

    /// <summary>Gets or sets the delay used by <see cref="FaultInjectionAction.Delay"/>.</summary>
    public TimeSpan Delay { get; set; } = TimeSpan.FromMilliseconds(10);

    /// <summary>Gets or sets how many <see cref="FaultInjectionAction.Reorder"/> deliveries form one batch.</summary>
    public int ReorderWindow { get; set; } = 2;
}
