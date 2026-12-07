//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//

namespace Jeninnet.CQRS.Idempotency.EntityFrameworkCore.Administration;

/// <summary>Read-only EF Core operations for consumer-inbox rows.</summary>
public sealed class EfInboxAdminStore(
    IDbContextFactory<IdempotencyDbContext> contextFactory,
    ITenantContext? tenant = null) : IInboxAdminStore {
    private readonly IDbContextFactory<IdempotencyDbContext> _contextFactory = contextFactory ?? throw new ArgumentNullException(nameof(contextFactory));
    private readonly ITenantContext? _tenant = tenant;

    /// <inheritdoc />
    public async Task<IReadOnlyList<AdminMessageSummary>> ListAsync(AdminMessageFilter filter, CancellationToken cancellationToken = default) {
        ArgumentNullException.ThrowIfNull(filter);

        await using var db = await _contextFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        var query = db.Inbox.AsNoTracking();

        if(!string.IsNullOrWhiteSpace(filter.TenantId)) {
            query = query.Where(row => row.TenantId == filter.TenantId);
        }

        if(!string.IsNullOrWhiteSpace(filter.Status)) {
            if(filter.Status.Equals("processed", StringComparison.OrdinalIgnoreCase)) {
                query = query.Where(static row => row.ProcessedAtUtc != null);
            } else if(filter.Status.Equals("pending", StringComparison.OrdinalIgnoreCase)) {
                query = query.Where(static row => row.ProcessedAtUtc == null);
            } else {
                return [];
            }
        }

        var candidates = await query.ToListAsync(cancellationToken).ConfigureAwait(false);
        var rows = candidates
            .Where(row => Matches(row, filter))
            .OrderByDescending(static row => row.ProcessedAtUtc ?? row.ReceivedAtUtc)
            .Skip(AdminStoreSupport.ClampOffset(filter.Offset))
            .Take(AdminStoreSupport.ClampLimit(filter.Limit))
            .Select(static row => ToSummary(row))
            .ToList();

        return rows;
    }

    /// <inheritdoc />
    public async Task<AdminMessageDetails?> GetAsync(string messageId, string? tenantId = null, CancellationToken cancellationToken = default) {
        ArgumentException.ThrowIfNullOrWhiteSpace(messageId);
        var resolvedTenant = tenantId ?? _tenant?.Current ?? string.Empty;

        await using var db = await _contextFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        var row = await db.Inbox
            .AsNoTracking()
            .FirstOrDefaultAsync(item => item.TenantId == resolvedTenant && item.MessageId == messageId, cancellationToken)
            .ConfigureAwait(false);

        return row is null ? null : new AdminMessageDetails(ToSummary(row), null);
    }

    private static bool Matches(InboxRecord row, AdminMessageFilter filter) {
        if(filter.NewerThanUtc is { } newer && row.ReceivedAtUtc < newer) {
            return false;
        }

        if(filter.OlderThanUtc is { } older && row.ReceivedAtUtc > older) {
            return false;
        }

        return true;
    }

    private static AdminMessageSummary ToSummary(InboxRecord row) =>
        new(
            row.MessageId,
            "inbox",
            "inbound",
            string.IsNullOrEmpty(row.TenantId) ? null : row.TenantId,
            row.ProcessedAtUtc is not null ? "processed" : "pending",
            row.ProcessedAtUtc ?? row.ReceivedAtUtc);
}
