//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//
namespace Jeninnet.CQRS.Scheduling;

/// <summary>
/// One scheduler leadership lease. Leadership is scoped so independent schedulers can share a
/// store without blocking each other. The row is advisory: row leases remain the final guard that
/// prevents two workers from firing the same due message.
/// </summary>
/// <param name="Scope">The leadership scope name.</param>
/// <param name="Owner">The worker that owns the lease.</param>
/// <param name="RenewedAtUtc">When the owner last acquired or renewed the lease.</param>
/// <param name="ExpiresAtUtc">When the lease expires if it is not renewed.</param>
public sealed record SchedulerLeaderLease(
    string Scope,
    string Owner,
    DateTimeOffset RenewedAtUtc,
    DateTimeOffset ExpiresAtUtc);

/// <summary>
/// Leadership store for the persistent scheduler. A worker calls <see cref="TryAcquireAsync"/> on
/// every poll: the first caller wins, the same owner renews, and another owner can take over after
/// the lease expires. The core package ships an in-memory store; the EF Core package ships a
/// durable one for multiple hosts.
/// </summary>
public interface ISchedulerLeaderStore {
    /// <summary>
    /// Tries to acquire leadership for <paramref name="scope"/>. When <paramref name="owner"/> is
    /// already the leader, the call renews the lease. Returns <see langword="null"/> when another
    /// owner holds an unexpired lease.
    /// </summary>
    /// <param name="scope">The leadership scope name.</param>
    /// <param name="owner">The worker owner id.</param>
    /// <param name="now">The current UTC time.</param>
    /// <param name="leaseDuration">How long the lease lasts.</param>
    /// <param name="cancellationToken">Cancels the write.</param>
    Task<SchedulerLeaderLease?> TryAcquireAsync(
        string scope,
        string owner,
        DateTimeOffset now,
        TimeSpan leaseDuration,
        CancellationToken cancellationToken = default);

    /// <summary>Releases leadership when <paramref name="owner"/> still holds it.</summary>
    /// <param name="scope">The leadership scope name.</param>
    /// <param name="owner">The worker owner id.</param>
    /// <param name="cancellationToken">Cancels the delete.</param>
    Task ReleaseAsync(string scope, string owner, CancellationToken cancellationToken = default);

    /// <summary>
    /// Reads the current leader row, including an expired lease. Returns <see langword="null"/>
    /// when no leader has ever been recorded for the scope.
    /// </summary>
    /// <param name="scope">The leadership scope name.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    Task<SchedulerLeaderLease?> GetAsync(string scope, CancellationToken cancellationToken = default);
}
