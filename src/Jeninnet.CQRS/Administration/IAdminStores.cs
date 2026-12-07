//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//

namespace Jeninnet.CQRS.Administration;

/// <summary>Read-only and safe mutation operations for outbox rows.</summary>
public interface IOutboxAdminStore {
    /// <summary>Lists outbox rows matching the filter.</summary>
    Task<IReadOnlyList<AdminMessageSummary>> ListAsync(AdminMessageFilter filter, CancellationToken cancellationToken = default);

    /// <summary>Gets one outbox row with its payload.</summary>
    Task<AdminMessageDetails?> GetAsync(string key, CancellationToken cancellationToken = default);

    /// <summary>Resets a row to pending so the relay can publish it again.</summary>
    Task<AdminReplayResult> ReplayAsync(string actor, string key, CancellationToken cancellationToken = default);

    /// <summary>Purges matching rows. Dry run is the default.</summary>
    Task<AdminPurgeResult> PurgeAsync(string actor, AdminMessageFilter filter, AdminPurgeOptions options, CancellationToken cancellationToken = default);
}

/// <summary>Read-only, replay, and purge operations for dead letters.</summary>
public interface IDeadLetterAdminStore {
    /// <summary>Lists dead letters matching the filter.</summary>
    Task<IReadOnlyList<AdminMessageSummary>> ListAsync(AdminMessageFilter filter, CancellationToken cancellationToken = default);

    /// <summary>Gets one dead letter with its payload.</summary>
    Task<AdminMessageDetails?> GetAsync(string key, CancellationToken cancellationToken = default);

    /// <summary>Replays one dead letter through the deferred pump.</summary>
    Task<AdminReplayResult> ReplayAsync(string actor, string key, CancellationToken cancellationToken = default);

    /// <summary>Purges matching dead letters. Dry run is the default.</summary>
    Task<AdminPurgeResult> PurgeAsync(string actor, AdminMessageFilter filter, AdminPurgeOptions options, CancellationToken cancellationToken = default);
}

/// <summary>Read-only, cancel, and reschedule operations for deferred messages.</summary>
public interface IDeferredAdminStore {
    /// <summary>Lists deferred messages matching the filter.</summary>
    Task<IReadOnlyList<AdminMessageSummary>> ListAsync(AdminMessageFilter filter, CancellationToken cancellationToken = default);

    /// <summary>Gets one deferred message with its payload.</summary>
    Task<AdminMessageDetails?> GetAsync(string key, CancellationToken cancellationToken = default);

    /// <summary>Cancels one deferred message.</summary>
    Task<AdminOperationResult> CancelAsync(string actor, string key, CancellationToken cancellationToken = default);

    /// <summary>Moves one deferred message to a new due instant.</summary>
    Task<AdminOperationResult> RescheduleAsync(string actor, string key, DateTimeOffset dueUtc, CancellationToken cancellationToken = default);
}

/// <summary>Read-only and terminal operations for sagas.</summary>
public interface ISagaAdminStore {
    /// <summary>Lists sagas matching the filter.</summary>
    Task<IReadOnlyList<AdminMessageSummary>> ListAsync(AdminMessageFilter filter, CancellationToken cancellationToken = default);

    /// <summary>Gets one saga with its serialized state.</summary>
    Task<AdminMessageDetails?> GetAsync(string stateType, string sagaId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Marks one saga terminal by executing the machine-declared terminate action. When the
    /// machine declares no terminate action, the operation is rejected instead of inventing a
    /// state name.
    /// </summary>
    Task<AdminOperationResult> MarkTerminalAsync(string actor, string stateType, string sagaId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Executes one operation the saga machine explicitly declared. The action is audited and
    /// rejected when the saga is terminal, the action is not declared, or it was already claimed.
    /// </summary>
    /// <param name="actor">The authenticated operator or administrative actor.</param>
    /// <param name="stateType">Assembly-qualified, full, or simple state type name.</param>
    /// <param name="sagaId">The correlated saga id.</param>
    /// <param name="action">The declared action name.</param>
    /// <param name="cancellationToken">Cancels the action.</param>
    Task<SagaActionExecutionResult> ExecuteActionAsync(
        string actor,
        string stateType,
        string sagaId,
        string action,
        CancellationToken cancellationToken = default);
}

/// <summary>
/// Read-only operations for consumer-inbox rows. The inbox has no mutation surface here: replay
/// and retention are owned by the broker or the pruning service.
/// </summary>
public interface IInboxAdminStore {
    /// <summary>Lists inbox rows matching the filter.</summary>
    Task<IReadOnlyList<AdminMessageSummary>> ListAsync(AdminMessageFilter filter, CancellationToken cancellationToken = default);

    /// <summary>Gets one inbox row; the inbox has no payload to expose.</summary>
    /// <param name="messageId">The broker-assigned message id.</param>
    /// <param name="tenantId">The tenant partition, or <see langword="null"/> for the ambient/global partition.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    Task<AdminMessageDetails?> GetAsync(string messageId, string? tenantId = null, CancellationToken cancellationToken = default);
}

/// <summary>Read-only operations for scheduler rows.</summary>
public interface ISchedulerAdminStore {
    /// <summary>Lists schedules matching the filter.</summary>
    Task<IReadOnlyList<AdminMessageSummary>> ListAsync(AdminMessageFilter filter, CancellationToken cancellationToken = default);

    /// <summary>Gets one schedule with its serialized payload.</summary>
    /// <param name="key">The stable schedule key.</param>
    /// <param name="tenantId">The tenant partition, or <see langword="null"/> for the ambient/global partition.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    Task<AdminMessageDetails?> GetAsync(string key, string? tenantId = null, CancellationToken cancellationToken = default);
}

/// <summary>Read-only operations for background-job rows.</summary>
public interface IJobAdminStore {
    /// <summary>Lists jobs matching the filter.</summary>
    Task<IReadOnlyList<AdminMessageSummary>> ListAsync(AdminMessageFilter filter, CancellationToken cancellationToken = default);

    /// <summary>Gets one job with its serialized payload.</summary>
    /// <param name="jobId">The job id.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    Task<AdminMessageDetails?> GetAsync(string jobId, CancellationToken cancellationToken = default);
}
