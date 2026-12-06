//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//
namespace Jeninnet.CQRS.Idempotency.EntityFrameworkCore;

/// <summary>
/// One durable scheduler leadership row. The scope is the primary key, so many independent
/// schedulers can share one database without blocking each other.
/// </summary>
public sealed class SchedulerLeaderRecord {
    /// <summary>Gets or sets the leadership scope name. Primary key.</summary>
    public string Scope { get; set; } = "default";

    /// <summary>Gets or sets the worker that owns the lease.</summary>
    public string Owner { get; set; } = string.Empty;

    /// <summary>Gets or sets when the owner last acquired or renewed the lease, in UTC.</summary>
    public DateTimeOffset RenewedAtUtc { get; set; }

    /// <summary>Gets or sets when the lease expires, in UTC.</summary>
    public DateTimeOffset ExpiresAtUtc { get; set; }

    /// <summary>Gets or sets the expiry as ticks for portable indexed comparisons.</summary>
    public long ExpiresAtTicks { get; set; }

    /// <summary>Gets or sets the optimistic-concurrency version.</summary>
    public long Version { get; set; }

    /// <summary>Gets or sets when the row last changed, in UTC.</summary>
    public DateTimeOffset UpdatedAtUtc { get; set; }
}
