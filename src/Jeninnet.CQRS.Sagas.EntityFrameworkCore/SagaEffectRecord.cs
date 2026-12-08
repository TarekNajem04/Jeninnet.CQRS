//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//
namespace Jeninnet.CQRS.Sagas.EntityFrameworkCore;

/// <summary>
/// One durable outgoing saga effect. The row is written in the same <c>SaveChanges</c> transaction
/// as the saga state and carries the serialized message, its runtime type, the execution shape, and
/// the lease/attempt bookkeeping used by the effect pump.
/// </summary>
public sealed class SagaEffectRecord {
    /// <summary>Gets or sets the tenant id. Part of the primary key; empty without tenancy.</summary>
    public string TenantId { get; set; } = string.Empty;

    /// <summary>Gets or sets the effect key. Part of the primary key.</summary>
    public string Key { get; set; } = string.Empty;

    /// <summary>Gets or sets the saga correlation id.</summary>
    public string SagaId { get; set; } = string.Empty;

    /// <summary>Gets or sets the assembly-qualified saga state type name.</summary>
    public string StateType { get; set; } = string.Empty;

    /// <summary>Gets or sets the <see cref="SagaEffectKind"/> value.</summary>
    public int Kind { get; set; }

    /// <summary>Gets or sets the assembly-qualified command or notification type name.</summary>
    public string MessageType { get; set; } = string.Empty;

    /// <summary>Gets or sets the assembly-qualified discarded result type name, when applicable.</summary>
    public string? ResultType { get; set; }

    /// <summary>Gets or sets the serialized message payload.</summary>
    public byte[] Payload { get; set; } = [];

    /// <summary>Gets or sets when the effect first became due, in UTC.</summary>
    public DateTime DueUtc { get; set; }

    /// <summary>Gets or sets when the next attempt is eligible, in UTC.</summary>
    public DateTime NextAttemptUtc { get; set; }

    /// <summary>Gets or sets how many executions have failed.</summary>
    public int Attempts { get; set; }

    /// <summary>Gets or sets the current lease owner.</summary>
    public string? LeaseOwner { get; set; }

    /// <summary>Gets or sets when the current lease expires, in UTC.</summary>
    public DateTime? LeaseExpiresAtUtc { get; set; }

    /// <summary>Gets or sets when the effect was marked terminal, in UTC.</summary>
    public DateTime? FailedAtUtc { get; set; }

    /// <summary>Gets or sets the full name of the last failure type.</summary>
    public string? LastErrorType { get; set; }

    /// <summary>Gets or sets the last failure message, bounded for the column.</summary>
    public string? LastErrorMessage { get; set; }

    /// <summary>Gets or sets when the row was created, in UTC.</summary>
    public DateTime CreatedAtUtc { get; set; }

    /// <summary>Gets or sets the optimistic token used by conditional lease updates.</summary>
    public long Version { get; set; }
}
