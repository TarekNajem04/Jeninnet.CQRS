//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//
namespace Jeninnet.CQRS.Idempotency.EntityFrameworkCore.Administration;

/// <summary>Shared EF purge pipeline for the admin stores.</summary>
internal static class EfAdminPurge {
    [System.Diagnostics.CodeAnalysis.SuppressMessage(
        "Major Code Smell",
        "S107:Methods should not have too many parameters",
        Justification = "Shared purge pipeline keeps the store callbacks explicit; callers are the two admin stores.")]
    internal static async Task<AdminPurgeResult> ExecuteAsync<TEntity>(
        IDbContextFactory<IdempotencyDbContext> contextFactory,
        IServiceProvider services,
        string kind,
        string actor,
        AdminMessageFilter filter,
        AdminPurgeOptions options,
        Func<IdempotencyDbContext, AdminMessageFilter, IQueryable<TEntity>> buildQuery,
        Func<TEntity, bool> matches,
        Func<TEntity, string> key,
        Func<IdempotencyDbContext, IReadOnlyCollection<string>, CancellationToken, Task<List<TEntity>>> loadByKeys,
        Action<IdempotencyDbContext, List<TEntity>> remove,
        CancellationToken cancellationToken)
        where TEntity : class {
        ArgumentNullException.ThrowIfNull(actor);
        ArgumentNullException.ThrowIfNull(filter);
        ArgumentNullException.ThrowIfNull(options);

        if(!options.DryRun && !options.Confirm) {
            await AdminStoreSupport.WriteAuditAsync(
                services,
                new AdminAuditRecord(DateTimeOffset.UtcNow, actor, kind, "purge", filter, 0, 0, false, false, "confirmation required"),
                cancellationToken).ConfigureAwait(false);

            throw new InvalidOperationException("Purge requires explicit confirmation. Run with dry run first.");
        }

        var success = false;
        var matched = 0;
        var removed = 0;

        try {
            await using var db = await contextFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
            var candidates = await buildQuery(db, filter)
                .AsNoTracking()
                .ToListAsync(cancellationToken)
                .ConfigureAwait(false);
            var matching = candidates.Where(matches).ToList();
            matched = matching.Count;

            if(!options.DryRun) {
                var keys = matching
                    .Take(Math.Clamp(options.BatchSize, 1, 5000))
                    .Select(key)
                    .ToList();

                if(keys.Count > 0) {
                    var rows = await loadByKeys(db, keys, cancellationToken).ConfigureAwait(false);

                    remove(db, rows);
                    removed = await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
                }
            }

            success = true;
            return new AdminPurgeResult(matched, removed, options.DryRun);
        }
        finally {
            await AdminStoreSupport.WriteAuditAsync(
                services,
                new AdminAuditRecord(DateTimeOffset.UtcNow, actor, kind, "purge", filter, matched, removed, options.DryRun, success),
                cancellationToken).ConfigureAwait(false);
        }
    }
}
