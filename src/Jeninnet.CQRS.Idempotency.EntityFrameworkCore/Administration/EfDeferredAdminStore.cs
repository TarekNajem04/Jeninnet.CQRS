//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//

using Jeninnet.CQRS.Administration;
using Microsoft.EntityFrameworkCore;

namespace Jeninnet.CQRS.Idempotency.EntityFrameworkCore.Administration;

/// <summary>EF Core admin operations for deferred messages.</summary>
public sealed class EfDeferredAdminStore(
    IDbContextFactory<IdempotencyDbContext> contextFactory,
    TimeProvider clock,
    IServiceProvider services) : IDeferredAdminStore {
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
            .OrderBy(static row => row.DueUtc)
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
        var row = await db.DeferredCommands
            .AsNoTracking()
            .FirstOrDefaultAsync(row => row.Key == key, cancellationToken)
            .ConfigureAwait(false);

        return row is null ? null : new AdminMessageDetails(ToSummary(row, _clock.GetUtcNow()), row.Payload);
    }

    /// <inheritdoc />
    public async Task<AdminOperationResult> CancelAsync(string actor, string key, CancellationToken cancellationToken = default) {
        ArgumentNullException.ThrowIfNull(actor);
        ArgumentNullException.ThrowIfNull(key);

        var success = false;
        var matched = 0;
        var affected = 0;
        string? error = null;
        try {
            await using var db = await _contextFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
            var row = await db.DeferredCommands
                .FirstOrDefaultAsync(row => row.Key == key, cancellationToken)
                .ConfigureAwait(false);

            if(row is null) {
                error = "not found";

                return new AdminOperationResult(key, false, error);
            }

            matched = 1;
            db.DeferredCommands.Remove(row);
            affected = await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            success = true;

            return new AdminOperationResult(key, true);
        }
        catch(Exception exception) {
            error = exception.Message;
            throw;
        }
        finally {
            await AdminStoreSupport.WriteAuditAsync(
                _services,
                new AdminAuditRecord(DateTimeOffset.UtcNow, actor, "deferred", "cancel", new AdminMessageFilter { Limit = 1 }, matched, affected, false, success, error),
                cancellationToken).ConfigureAwait(false);
        }
    }

    /// <inheritdoc />
    public async Task<AdminOperationResult> RescheduleAsync(string actor, string key, DateTimeOffset dueUtc, CancellationToken cancellationToken = default) {
        ArgumentNullException.ThrowIfNull(actor);
        ArgumentNullException.ThrowIfNull(key);

        var success = false;
        var matched = 0;
        var affected = 0;
        string? error = null;
        try {
            await using var db = await _contextFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
            var row = await db.DeferredCommands
                .FirstOrDefaultAsync(row => row.Key == key, cancellationToken)
                .ConfigureAwait(false);

            if(row is null) {
                error = "not found";

                return new AdminOperationResult(key, false, error);
            }

            matched = 1;
            row.DueUtc = dueUtc;
            row.Version++;
            affected = await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            success = true;

            return new AdminOperationResult(key, true);
        }
        catch(Exception exception) {
            error = exception.Message;
            throw;
        }
        finally {
            await AdminStoreSupport.WriteAuditAsync(
                _services,
                new AdminAuditRecord(DateTimeOffset.UtcNow, actor, "deferred", "reschedule", new AdminMessageFilter { Limit = 1 }, matched, affected, false, success, error),
                cancellationToken).ConfigureAwait(false);
        }
    }

    private static IQueryable<DeferredRecord> BuildQuery(IdempotencyDbContext db, AdminMessageFilter filter) {
        IQueryable<DeferredRecord> query = db.DeferredCommands;

        if(!string.IsNullOrWhiteSpace(filter.TenantId)) {
            query = query.Where(row => row.TenantId == filter.TenantId);
        }

        if(!string.IsNullOrWhiteSpace(filter.MessageType)) {
            query = query.Where(row => row.CommandType.Contains(filter.MessageType));
        }

        if(!string.IsNullOrWhiteSpace(filter.CorrelationId)) {
            query = query.Where(row => row.Key.Contains(filter.CorrelationId));
        }

        return query;
    }

    private static bool Matches(DeferredRecord row, AdminMessageFilter filter, DateTimeOffset now) {
        if(filter.NewerThanUtc is { } newer && row.DueUtc < newer) {
            return false;
        }

        if(filter.OlderThanUtc is { } older && row.DueUtc > older) {
            return false;
        }

        return string.IsNullOrWhiteSpace(filter.Status)
            || StatusOf(row, now).Equals(filter.Status, StringComparison.OrdinalIgnoreCase);
    }

    private static string StatusOf(DeferredRecord row, DateTimeOffset now) => row.DueUtc <= now ? "due" : "scheduled";

    private static AdminMessageSummary ToSummary(DeferredRecord row, DateTimeOffset now) {
        return new AdminMessageSummary(
            row.Key,
            "deferred",
            AdminStoreSupport.SimplifyTypeName(row.CommandType),
            string.IsNullOrWhiteSpace(row.TenantId) ? null : row.TenantId,
            StatusOf(row, now),
            row.DueUtc,
            0,
            null,
            null,
            row.Payload.Length > 256 ? row.Payload[..256] : row.Payload,
            AdminHeaderRedaction.Redact(null));
    }
}
