//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//

using Jeninnet.CQRS.Administration;
using Microsoft.EntityFrameworkCore;

namespace Jeninnet.CQRS.Idempotency.EntityFrameworkCore.Administration;

/// <summary>EF Core admin operations for dead letters.</summary>
public sealed class EfDeadLetterAdminStore(
    IDbContextFactory<IdempotencyDbContext> contextFactory,
    TimeProvider clock,
    IServiceProvider services) : IDeadLetterAdminStore {
    private readonly IDbContextFactory<IdempotencyDbContext> _contextFactory = contextFactory ?? throw new ArgumentNullException(nameof(contextFactory));
    private readonly TimeProvider _clock = clock ?? throw new ArgumentNullException(nameof(clock));
    private readonly IServiceProvider _services = services ?? throw new ArgumentNullException(nameof(services));

    /// <inheritdoc />
    public async Task<IReadOnlyList<AdminMessageSummary>> ListAsync(AdminMessageFilter filter, CancellationToken cancellationToken = default) {
        ArgumentNullException.ThrowIfNull(filter);

        await using var db = await _contextFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        var candidates = await BuildQuery(db, filter)
            .AsNoTracking()
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        var rows = candidates
            .Where(row => Matches(row, filter))
            .OrderByDescending(static row => row.LastFailedAtUtc)
            .Skip(AdminStoreSupport.ClampOffset(filter.Offset))
            .Take(AdminStoreSupport.ClampLimit(filter.Limit))
            .Select(ToSummary)
            .ToList();

        return rows;
    }

    /// <inheritdoc />
    public async Task<AdminMessageDetails?> GetAsync(string key, CancellationToken cancellationToken = default) {
        ArgumentNullException.ThrowIfNull(key);

        await using var db = await _contextFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        var row = await db.DeadLetters
            .AsNoTracking()
            .FirstOrDefaultAsync(row => row.Key == key, cancellationToken)
            .ConfigureAwait(false);

        return row is null ? null : new AdminMessageDetails(ToSummary(row), row.Payload);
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
            var exists = await db.DeadLetters
                .AsNoTracking()
                .AnyAsync(row => row.Key == key, cancellationToken)
                .ConfigureAwait(false);

            if(!exists) {
                error = "not found";

                return new AdminReplayResult(key, false, false, error);
            }

            matched = 1;
            var dispatcher = _services.GetService<IDeferredDispatcher>();
            if(dispatcher is null) {
                error = "deferred dispatcher is not registered";
                return new AdminReplayResult(key, true, false, error);
            }

            var replayed = await dispatcher.ReplayAsync(key, cancellationToken).ConfigureAwait(false);
            success = replayed;
            affected = replayed ? 1 : 0;
            if(!replayed) {
                error = "replay was rejected";
            }

            return new AdminReplayResult(key, true, replayed, replayed ? null : error);
        }
        catch(Exception exception) {
            error = exception.Message;
            throw;
        }
        finally {
            await AdminStoreSupport.WriteAuditAsync(
                _services,
                new AdminAuditRecord(DateTimeOffset.UtcNow, actor, "dead-letter", "replay", new AdminMessageFilter { Limit = 1 }, matched, affected, false, success, error),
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
                new AdminAuditRecord(DateTimeOffset.UtcNow, actor, "dead-letter", "purge", filter, 0, 0, false, false, "confirmation required"),
                cancellationToken).ConfigureAwait(false);

            throw new InvalidOperationException("Purge requires explicit confirmation. Run with dry run first.");
        }

        var success = false;
        var matched = 0;
        var removed = 0;
        try {
            await using var db = await _contextFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
            var candidates = await BuildQuery(db, filter)
                .AsNoTracking()
                .ToListAsync(cancellationToken)
                .ConfigureAwait(false);
            var matching = candidates.Where(row => Matches(row, filter)).OrderBy(static row => row.LastFailedAtUtc).ToList();
            matched = matching.Count;

            if(!options.DryRun) {
                var keys = matching
                    .Take(Math.Clamp(options.BatchSize, 1, 5000))
                    .Select(static row => row.Key)
                    .ToList();

                if(keys.Count > 0) {
                    var rows = await db.DeadLetters
                        .Where(row => keys.Contains(row.Key))
                        .ToListAsync(cancellationToken)
                        .ConfigureAwait(false);

                    db.DeadLetters.RemoveRange(rows);
                    removed = await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
                }
            }

            success = true;
            return new AdminPurgeResult(matched, removed, options.DryRun);
        }
        finally {
            await AdminStoreSupport.WriteAuditAsync(
                _services,
                new AdminAuditRecord(DateTimeOffset.UtcNow, actor, "dead-letter", "purge", filter, matched, removed, options.DryRun, success),
                cancellationToken).ConfigureAwait(false);
        }
    }

    private static IQueryable<DeadLetterRecord> BuildQuery(IdempotencyDbContext db, AdminMessageFilter filter) {
        IQueryable<DeadLetterRecord> query = db.DeadLetters;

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

    private static bool Matches(DeadLetterRecord row, AdminMessageFilter filter) {
        if(filter.NewerThanUtc is { } newer && row.LastFailedAtUtc < newer) {
            return false;
        }

        if(filter.OlderThanUtc is { } older && row.LastFailedAtUtc > older) {
            return false;
        }

        return string.IsNullOrWhiteSpace(filter.Status)
            || filter.Status.Equals("failed", StringComparison.OrdinalIgnoreCase);
    }

    private static AdminMessageSummary ToSummary(DeadLetterRecord row) {
        return new AdminMessageSummary(
            row.Key,
            "dead-letter",
            AdminStoreSupport.SimplifyTypeName(row.CommandType),
            string.IsNullOrWhiteSpace(row.TenantId) ? null : row.TenantId,
            "failed",
            row.LastFailedAtUtc,
            row.Attempts,
            row.LastErrorType,
            row.LastErrorMessage,
            row.Payload.Length > 256 ? row.Payload[..256] : row.Payload,
            AdminHeaderRedaction.Redact(null));
    }
}
