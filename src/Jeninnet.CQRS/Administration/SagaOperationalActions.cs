//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//

namespace Jeninnet.CQRS.Administration;

/// <summary>The operations a saga machine may declare for an operator.</summary>
public enum SagaOperationalActionKind {
    /// <summary>Re-dispatches a machine-declared command or notification.</summary>
    Retry = 0,

    /// <summary>Moves the saga to a machine-declared terminal state.</summary>
    Terminate = 1,

    /// <summary>Runs the declared compensation stack, then moves to a terminal state.</summary>
    Compensate = 2,
}

/// <summary>
/// One explicitly declared saga operation. The machine owns the name, kind, optional allowed
/// state, and terminal target; the admin layer never invents an operation.
/// </summary>
/// <param name="Name">The stable operation name used by the API.</param>
/// <param name="Kind">Retry, terminate, or compensate.</param>
/// <param name="TargetState">The terminal state written by terminate/compensate, when applicable.</param>
/// <param name="AllowedState">The only source state allowed, or <see langword="null"/> for any non-terminal state.</param>
/// <param name="Description">An optional operator-facing description.</param>
public sealed record SagaOperationalActionInfo(
    string Name,
    SagaOperationalActionKind Kind,
    string? TargetState = null,
    string? AllowedState = null,
    string? Description = null);

/// <summary>
/// The outcome of one operator action. A missing saga or unknown/duplicate action is a value,
/// not an exception, so the admin API can return a precise non-fatal response.
/// </summary>
/// <param name="SagaId">The correlated saga id.</param>
/// <param name="Action">The requested action name.</param>
/// <param name="Found">Whether the saga row exists.</param>
/// <param name="Executed">Whether the action ran and was persisted.</param>
/// <param name="Duplicate">Whether the same action was already claimed for this saga.</param>
/// <param name="Error">The rejection or execution failure, when any.</param>
public sealed record SagaActionExecutionResult(
    string SagaId,
    string Action,
    bool Found,
    bool Executed,
    bool Duplicate = false,
    string? Error = null);

/// <summary>
/// Executes one declared saga action through the saga runtime. Implemented by the saga package;
/// the admin store delegates to this seam so the dashboard never edits state JSON directly.
/// </summary>
public interface ISagaActionExecutor {
    /// <summary>Executes one named action for one saga.</summary>
    /// <param name="actor">The authenticated operator or administrative actor.</param>
    /// <param name="stateType">Assembly-qualified, full, or simple state type name.</param>
    /// <param name="sagaId">The correlated saga id.</param>
    /// <param name="action">The declared action name.</param>
    /// <param name="cancellationToken">Cancels the action.</param>
    Task<SagaActionExecutionResult> ExecuteAsync(
        string actor,
        string stateType,
        string sagaId,
        string action,
        CancellationToken cancellationToken = default);
}
