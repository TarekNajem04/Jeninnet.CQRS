//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//
namespace Jeninnet.CQRS.Idempotency.EntityFrameworkCore;

/// <summary>
/// Durable <see cref="ISchedulerLeaderStore"/> over <see cref="IdempotencyDbContext"/>. Acquisition
/// is a version-guarded conditional update, so one leader exists per scope even when several hosts
/// poll at the same instant. A crashed leader is replaced after the lease expires.
/// </summary>
/// <param name="factory">Creates short-lived idempotency contexts. Never <see langword="null"/>.</param>
public sealed class EfSchedulerLeaderStore(IDbContextFactory<IdempotencyDbContext> factory) : ISchedulerLeaderStore {
    private readonly IDbContextFactory<IdempotencyDbContext> _factory = factory ?? throw new ArgumentNullException(nameof(factory));

    /// <inheritdoc />
    public async Task<SchedulerLeaderLease?> TryAcquireAsync(
        string scope,
        string owner,
        DateTimeOffset now,
        TimeSpan leaseDuration,
        CancellationToken cancellationToken = default) {
        Validate(scope, owner);

        if(leaseDuration <= TimeSpan.Zero) {
            throw new ArgumentOutOfRangeException(nameof(leaseDuration), leaseDuration, "Lease duration must be greater than zero.");
        }

        var expiresAtUtc = now + leaseDuration;
        var nowTicks = now.UtcTicks;
        await using var db = await _factory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        var existing = await db.SchedulerLeaders
            .AsNoTracking()
            .FirstOrDefaultAsync(record => record.Scope == scope, cancellationToken)
            .ConfigureAwait(false);

        if(existing is null) {
            var record = new SchedulerLeaderRecord {
                Scope = scope,
                Owner = owner,
                RenewedAtUtc = now,
                ExpiresAtUtc = expiresAtUtc,
                ExpiresAtTicks = expiresAtUtc.UtcTicks,
                Version = 1,
                UpdatedAtUtc = now,
            };

            db.SchedulerLeaders.Add(record);

            try {
                await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

                return new SchedulerLeaderLease(scope, owner, now, expiresAtUtc);
            }
            catch(DbUpdateException) {
                // Another host inserted the scope first; its lease wins until it expires.
                return null;
            }
        }

        var updated = await db.SchedulerLeaders
            .Where(record => record.Scope == scope &&
                             record.Version == existing.Version &&
                             (record.Owner == owner || record.ExpiresAtTicks <= nowTicks))
            .ExecuteUpdateAsync(
                setters => setters
                    .SetProperty(static record => record.Owner, owner)
                    .SetProperty(static record => record.RenewedAtUtc, now)
                    .SetProperty(static record => record.ExpiresAtUtc, expiresAtUtc)
                    .SetProperty(static record => record.ExpiresAtTicks, expiresAtUtc.UtcTicks)
                    .SetProperty(static record => record.Version, existing.Version + 1)
                    .SetProperty(static record => record.UpdatedAtUtc, now),
                cancellationToken).ConfigureAwait(false);

        return updated is 1
            ? new SchedulerLeaderLease(scope, owner, now, expiresAtUtc)
            : null;
    }

    /// <inheritdoc />
    public async Task ReleaseAsync(string scope, string owner, CancellationToken cancellationToken = default) {
        Validate(scope, owner);

        await using var db = await _factory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        await db.SchedulerLeaders
            .Where(record => record.Scope == scope && record.Owner == owner)
            .ExecuteDeleteAsync(cancellationToken)
            .ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task<SchedulerLeaderLease?> GetAsync(string scope, CancellationToken cancellationToken = default) {
        ArgumentException.ThrowIfNullOrWhiteSpace(scope);

        await using var db = await _factory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        var record = await db.SchedulerLeaders
            .AsNoTracking()
            .FirstOrDefaultAsync(item => item.Scope == scope, cancellationToken)
            .ConfigureAwait(false);

        return record is null
            ? null
            : new SchedulerLeaderLease(record.Scope, record.Owner, record.RenewedAtUtc, record.ExpiresAtUtc);
    }

    private static void Validate(string scope, string owner) {
        ArgumentException.ThrowIfNullOrWhiteSpace(scope);
        ArgumentException.ThrowIfNullOrWhiteSpace(owner);
    }
}
