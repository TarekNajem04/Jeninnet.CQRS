//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//
namespace Jeninnet.CQRS.Sagas.EntityFrameworkCore;

/// <summary>
/// One durable saga timeline row. Rows are append-only and keyed by the state type plus saga id;
/// the identity column preserves append order when timestamps tie.
/// </summary>
public sealed class SagaTimelineRecordEntity {
    /// <summary>Gets or sets the tenant id; empty without tenancy.</summary>
    public string TenantId { get; set; } = string.Empty;

    /// <summary>Gets or sets the identity key.</summary>
    public long Id { get; set; }

    /// <summary>Gets or sets the assembly-qualified state type name.</summary>
    public string StateType { get; set; } = string.Empty;

    /// <summary>Gets or sets the saga correlation id.</summary>
    public string SagaId { get; set; } = string.Empty;

    /// <summary>Gets or sets when the entry was observed, in UTC.</summary>
    public DateTimeOffset TimestampUtc { get; set; }

    /// <summary>Gets or sets the entry kind.</summary>
    public SagaTimelineKind Kind { get; set; }

    /// <summary>Gets or sets the state before the transition.</summary>
    public string? FromState { get; set; }

    /// <summary>Gets or sets the state after the transition.</summary>
    public string? ToState { get; set; }

    /// <summary>Gets or sets the simple event message type name.</summary>
    public string? MessageType { get; set; }

    /// <summary>Gets or sets the dispatch outcome name.</summary>
    public string? Status { get; set; }

    /// <summary>Gets or sets the saga row version after a saved transition.</summary>
    public long? Version { get; set; }

    /// <summary>Gets or sets whether the event came from a declared saga timeout.</summary>
    public bool IsTimeout { get; set; }

    /// <summary>Gets or sets the compensation step id.</summary>
    public string? StepId { get; set; }

    /// <summary>Gets or sets the failure exception type.</summary>
    public string? ErrorType { get; set; }

    /// <summary>Gets or sets the failure message.</summary>
    public string? ErrorMessage { get; set; }
}
