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

    /// <summary>Marks one saga terminal without deleting its row.</summary>
    Task<AdminOperationResult> MarkTerminalAsync(string actor, string stateType, string sagaId, CancellationToken cancellationToken = default);
}
