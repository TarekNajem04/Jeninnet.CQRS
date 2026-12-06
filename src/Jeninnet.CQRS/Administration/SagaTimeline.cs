//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//

namespace Jeninnet.CQRS.Administration;

/// <summary>The kind of one entry in a saga timeline.</summary>
public enum SagaTimelineKind {
    /// <summary>An event moved the saga, created it, or was ignored by its transition table.</summary>
    Transition = 0,

    /// <summary>A completed step was undone while a failure transition ran.</summary>
    Compensation = 1,

    /// <summary>A transition or follow-up failed.</summary>
    Fault = 2,
}

/// <summary>
/// One append-only entry in a saga's operational timeline. The entry is written by the saga
/// timeline observer and is safe to display without deserializing the saga state.
/// </summary>
/// <param name="SagaId">The saga correlation id.</param>
/// <param name="StateType">The assembly-qualified state type name used by the saga store.</param>
/// <param name="TimestampUtc">When the entry was observed.</param>
/// <param name="Kind">Transition, compensation, or fault.</param>
/// <param name="FromState">The state before the transition, when known.</param>
/// <param name="ToState">The state after the transition, when known.</param>
/// <param name="MessageType">The simple event message type name, when known.</param>
/// <param name="Status">The dispatch outcome name, when known.</param>
/// <param name="Version">The saga row version after a saved transition.</param>
/// <param name="IsTimeout">Whether the event came from a declared saga timeout.</param>
/// <param name="StepId">The compensation step id, when <paramref name="Kind"/> is compensation.</param>
/// <param name="ErrorType">The failure exception type, when <paramref name="Kind"/> is fault.</param>
/// <param name="ErrorMessage">The failure message, when <paramref name="Kind"/> is fault.</param>
public sealed record SagaTimelineEntry(
    string SagaId,
    string StateType,
    DateTimeOffset TimestampUtc,
    SagaTimelineKind Kind,
    string? FromState = null,
    string? ToState = null,
    string? MessageType = null,
    string? Status = null,
    long? Version = null,
    bool IsTimeout = false,
    string? StepId = null,
    string? ErrorType = null,
    string? ErrorMessage = null);

/// <summary>
/// Persistence seam for the saga timeline. The saga package ships an in-memory store; the EF Core
/// package ships a durable one. Appends must not change the saga outcome.
/// </summary>
public interface ISagaTimelineStore {
    /// <summary>Appends one entry.</summary>
    /// <param name="entry">The entry to append. Never <see langword="null"/>.</param>
    /// <param name="cancellationToken">Cancels the write.</param>
    Task AppendAsync(SagaTimelineEntry entry, CancellationToken cancellationToken = default);

    /// <summary>
    /// Lists entries for one saga in chronological order. When the store holds more than
    /// <paramref name="limit"/> entries, the most recent entries are returned.
    /// </summary>
    /// <param name="stateType">The assembly-qualified state type name.</param>
    /// <param name="sagaId">The saga correlation id.</param>
    /// <param name="limit">The maximum number of entries to return.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    Task<IReadOnlyList<SagaTimelineEntry>> ListAsync(
        string stateType,
        string sagaId,
        int limit = 200,
        CancellationToken cancellationToken = default);
}

/// <summary>Bounds for the saga timeline stores.</summary>
public sealed class SagaTimelineOptions {
    /// <summary>
    /// Gets or sets how many entries are retained per saga. Older entries are trimmed first.
    /// Default is 500.
    /// </summary>
    public int MaxEntriesPerSaga { get; set; } = 500;
}

