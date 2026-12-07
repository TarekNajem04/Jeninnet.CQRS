//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//

namespace Jeninnet.CQRS.Idempotency.EntityFrameworkCore.Administration;

/// <summary>Read-only EF Core operations for scheduler rows.</summary>
public sealed class EfSchedulerAdminStore(
    IDbContextFactory<IdempotencyDbContext> contextFactory,
    TimeProvider clock,
    ITenantContext? tenant = null) : ISchedulerAdminStore {
    private readonly IDbContextFactory<IdempotencyDbContext> _contextFactory = contextFactory ?? throw new ArgumentNullException(nameof(contextFactory));
    private readonly TimeProvider _clock = clock ?? throw new ArgumentNullException(nameof(clock));
    private readonly ITenantContext? _tenant = tenant;

    /// <inheritdoc />
    public async Task<IReadOnlyList<AdminMessageSummary>> ListAsync(AdminMessageFilter filter, CancellationToken cancellationToken = default) {
        ArgumentNullException.ThrowIfNull(filter);

        await using var db = await _contextFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        var now = _clock.GetUtcNow();
        var nowTicks = now.UtcTicks;
        var query = db.ScheduledMessages.AsNoTracking();

        if(!string.IsNullOrWhiteSpace(filter.TenantId)) {
            query = query.Where(row => row.TenantId == filter.TenantId);
        }

        if(!string.IsNullOrWhiteSpace(filter.MessageType)) {
            query = query.Where(row => row.MessageType.Contains(filter.MessageType));
        }

        if(filter.NewerThanUtc is { } newer) {
            var newerTicks = newer.UtcTicks;
            query = query.Where(row => row.NextRunTicks >= newerTicks);
        }

        if(filter.OlderThanUtc is { } older) {
            var olderTicks = older.UtcTicks;
            query = query.Where(row => row.NextRunTicks <= olderTicks);
        }

        if(!string.IsNullOrWhiteSpace(filter.Status)) {
            if(filter.Status.Equals("leased", StringComparison.OrdinalIgnoreCase)) {
                query = query.Where(row => row.LeaseOwner != null && row.LeaseExpiresTicks > nowTicks);
            } else if(filter.Status.Equals("due", StringComparison.OrdinalIgnoreCase)) {
                query = query.Where(row => row.NextRunTicks <= nowTicks);
            } else if(filter.Status.Equals("scheduled", StringComparison.OrdinalIgnoreCase)) {
                query = query.Where(row => row.NextRunTicks > nowTicks);
            } else {
                return [];
            }
        }

        var rows = await query
            .OrderBy(static row => row.NextRunTicks)
            .ThenBy(static row => row.Key)
            .Skip(AdminStoreSupport.ClampOffset(filter.Offset))
            .Take(AdminStoreSupport.ClampLimit(filter.Limit))
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        return rows.ConvertAll(row => ToSummary(row, now));
    }

    /// <inheritdoc />
    public async Task<AdminMessageDetails?> GetAsync(string key, string? tenantId = null, CancellationToken cancellationToken = default) {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        var resolvedTenant = tenantId ?? _tenant?.Current ?? string.Empty;

        await using var db = await _contextFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        var row = await db.ScheduledMessages
            .AsNoTracking()
            .FirstOrDefaultAsync(item => item.TenantId == resolvedTenant && item.Key == key, cancellationToken)
            .ConfigureAwait(false);

        return row is null
            ? null
            : new AdminMessageDetails(ToSummary(row, _clock.GetUtcNow()), PayloadText.Encode(row.Payload));
    }

    private static AdminMessageSummary ToSummary(ScheduledMessageRecord row, DateTimeOffset now) =>
        new(
            row.Key,
            "scheduler",
            AdminStoreSupport.SimplifyTypeName(row.MessageType),
            string.IsNullOrEmpty(row.TenantId) ? null : row.TenantId,
            StatusOf(row, now),
            row.NextRunUtc,
            row.Attempts,
            row.LastErrorType,
            row.LastErrorMessage);

    private static string StatusOf(ScheduledMessageRecord row, DateTimeOffset now) =>
        row.LeaseOwner is not null && row.LeaseExpiresAtUtc is { } expiry && expiry > now
            ? "leased"
            : row.NextRunUtc <= now
                ? "due"
                : "scheduled";
}
