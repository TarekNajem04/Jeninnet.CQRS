//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//

using Jeninnet.CQRS.Administration;
using Microsoft.EntityFrameworkCore;

namespace Jeninnet.CQRS.Idempotency.EntityFrameworkCore.Administration;

/// <summary>EF Core admin operations for outbox rows.</summary>
public sealed class EfOutboxAdminStore(
    IDbContextFactory<IdempotencyDbContext> contextFactory,
    TimeProvider clock,
    IServiceProvider services) : IOutboxAdminStore {
    private readonly IDbContextFactory<IdempotencyDbContext> _contextFactory = contextFactory ?? throw new ArgumentNullException(nameof(contextFactory));
    private readonly TimeProvider _clock = clock ?? throw new ArgumentNullException(nameof(clock));
    private readonly IServiceProvider _services = services ?? throw new ArgumentNullException(nameof(services));

    /// <inheritdoc />
    public async Task<IReadOnlyList<AdminMessageSummary>> ListAsync(AdminMessageFilter filter, CancellationToken cancellationToken = default) {
        ArgumentNullException.ThrowIfNull(filter);

        await using var db = await _contextFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        var now = _clock.GetUtcNow();
        var candidates = await BuildQuery(db, filter)
            .AsNoTracking()
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        var rows = candidates
            .Where(row => Matches(row, filter, now))
            .OrderByDescending(static row => row.StagedAtUtc)
            .Skip(AdminStoreSupport.ClampOffset(filter.Offset))
            .Take(AdminStoreSupport.ClampLimit(filter.Limit))
            .Select(row => ToSummary(row, now))
            .ToList();

        return rows;
    }

    /// <inheritdoc />
    public async Task<AdminMessageDetails?> GetAsync(string key, CancellationToken cancellationToken = default) {
        ArgumentNullException.ThrowIfNull(key);

        await using var db = await _contextFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        var row = await db.OutboxNotifications
            .AsNoTracking()
            .FirstOrDefaultAsync(row => row.Key == key, cancellationToken)
            .ConfigureAwait(false);

        return row is null ? null : new AdminMessageDetails(ToSummary(row, _clock.GetUtcNow()), row.Payload);
    }

    /// <inheritdoc />
    public async Task<AdminReplayResult> ReplayAsync(string actor, string key, CancellationToken cancellationToken = default) {
        ArgumentNullException.ThrowIfNull(actor);
        ArgumentNullException.ThrowIfNull(key);

        var success = false;
        var matched = 0;
        var affected = 0;
        string? error = null;
        try {
            await using var db = await _contextFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
            var row = await db.OutboxNotifications
                .FirstOrDefaultAsync(row => row.Key == key, cancellationToken)
                .ConfigureAwait(false);

            if(row is null) {
                error = "not found";

                return new AdminReplayResult(key, false, false, error);
            }

            matched = 1;
            row.CompletedAtUtc = null;
            row.LeaseOwner = null;
            row.LeaseExpiresAtUtc = null;
            row.NextAttemptUtc = null;
            row.Attempts = 0;
            row.LastErrorType = null;
            row.LastErrorMessage = null;
            row.Version++;

            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            success = true;
            affected = 1;

            return new AdminReplayResult(key, true, true);
        }
        catch(Exception exception) {
            error = exception.Message;
            throw;
        }
        finally {
            await AdminStoreSupport.WriteAuditAsync(
                _services,
                new AdminAuditRecord(DateTimeOffset.UtcNow, actor, "outbox", "replay", new AdminMessageFilter { Limit = 1 }, matched, affected, false, success, error),
                cancellationToken).ConfigureAwait(false);
        }
    }

    /// <inheritdoc />
    public async Task<AdminPurgeResult> PurgeAsync(string actor, AdminMessageFilter filter, AdminPurgeOptions options, CancellationToken cancellationToken = default) {
        ArgumentNullException.ThrowIfNull(actor);
        ArgumentNullException.ThrowIfNull(filter);
        ArgumentNullException.ThrowIfNull(options);

        if(!options.DryRun && !options.Confirm) {
            await AdminStoreSupport.WriteAuditAsync(
                _services,
                new AdminAuditRecord(DateTimeOffset.UtcNow, actor, "outbox", "purge", filter, 0, 0, false, false, "confirmation required"),
                cancellationToken).ConfigureAwait(false);

            throw new InvalidOperationException("Purge requires explicit confirmation. Run with dry run first.");
        }

        var success = false;
        var matched = 0;
        var removed = 0;
        try {
            await using var db = await _contextFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
            var now = _clock.GetUtcNow();
            var candidates = await BuildQuery(db, filter)
                .AsNoTracking()
                .ToListAsync(cancellationToken)
                .ConfigureAwait(false);
            var matching = candidates.Where(row => Matches(row, filter, now)).OrderBy(static row => row.StagedAtUtc).ToList();
            matched = matching.Count;

            if(!options.DryRun) {
                var keys = matching
                    .Take(Math.Clamp(options.BatchSize, 1, 5000))
                    .Select(static row => row.Key)
                    .ToList();

                if(keys.Count > 0) {
                    var rows = await db.OutboxNotifications
                        .Where(row => keys.Contains(row.Key))
                        .ToListAsync(cancellationToken)
                        .ConfigureAwait(false);

                    db.OutboxNotifications.RemoveRange(rows);
                    removed = await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
                }
            }

            success = true;
            return new AdminPurgeResult(matched, removed, options.DryRun);
        }
        finally {
            await AdminStoreSupport.WriteAuditAsync(
                _services,
                new AdminAuditRecord(DateTimeOffset.UtcNow, actor, "outbox", "purge", filter, matched, removed, options.DryRun, success),
                cancellationToken).ConfigureAwait(false);
        }
    }

    private static IQueryable<OutboxRecord> BuildQuery(IdempotencyDbContext db, AdminMessageFilter filter) {
        IQueryable<OutboxRecord> query = db.OutboxNotifications;

        if(!string.IsNullOrWhiteSpace(filter.TenantId)) {
            query = query.Where(row => row.TenantId == filter.TenantId);
        }

        if(!string.IsNullOrWhiteSpace(filter.MessageType)) {
            query = query.Where(row => row.NotificationType.Contains(filter.MessageType));
        }

        if(!string.IsNullOrWhiteSpace(filter.CorrelationId)) {
            query = query.Where(row => row.Key.Contains(filter.CorrelationId));
        }

        return query;
    }

    private static bool Matches(OutboxRecord row, AdminMessageFilter filter, DateTimeOffset now) {
        if(filter.NewerThanUtc is { } newer && row.StagedAtUtc < newer) {
            return false;
        }

        if(filter.OlderThanUtc is { } older && row.StagedAtUtc > older) {
            return false;
        }

        return string.IsNullOrWhiteSpace(filter.Status)
            || StatusOf(row, now).Equals(filter.Status, StringComparison.OrdinalIgnoreCase);
    }

    private static string StatusOf(OutboxRecord row, DateTimeOffset now) {
        return row.CompletedAtUtc is not null
            ? "completed"
            : row.LeaseOwner is not null
                ? "leased"
                : row.NextAttemptUtc is not null && row.NextAttemptUtc > now
                    ? "retry"
                    : "pending";
    }

    private static AdminMessageSummary ToSummary(OutboxRecord row, DateTimeOffset now) {
        var status = StatusOf(row, now);

        return new AdminMessageSummary(
            row.Key,
            "outbox",
            AdminStoreSupport.SimplifyTypeName(row.NotificationType),
            string.IsNullOrWhiteSpace(row.TenantId) ? null : row.TenantId,
            status,
            row.StagedAtUtc,
            row.Attempts,
            row.LastErrorType,
            row.LastErrorMessage,
            row.Payload.Length > 256 ? row.Payload[..256] : row.Payload,
            AdminHeaderRedaction.Redact(null));
    }
}
