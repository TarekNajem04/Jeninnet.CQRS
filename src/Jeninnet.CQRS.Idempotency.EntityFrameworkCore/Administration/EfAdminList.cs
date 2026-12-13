//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//
namespace Jeninnet.CQRS.Idempotency.EntityFrameworkCore.Administration;

/// <summary>Shared EF admin list pipeline for the admin stores.</summary>
internal static class EfAdminList {
    internal static async Task<IReadOnlyList<AdminMessageSummary>> QueryAsync<TEntity>(
        IDbContextFactory<IdempotencyDbContext> contextFactory,
        AdminMessageFilter filter,
        Func<IdempotencyDbContext, AdminMessageFilter, IQueryable<TEntity>> buildQuery,
        Func<TEntity, bool> matches,
        Func<IEnumerable<TEntity>, IOrderedEnumerable<TEntity>> order,
        Func<TEntity, AdminMessageSummary> toSummary,
        CancellationToken cancellationToken)
        where TEntity : class {
        ArgumentNullException.ThrowIfNull(filter);

        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        var candidates = await buildQuery(db, filter)
            .AsNoTracking()
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        return [.. order(candidates.Where(matches))
            .Skip(AdminStoreSupport.ClampOffset(filter.Offset))
            .Take(AdminStoreSupport.ClampLimit(filter.Limit))
            .Select(toSummary)];
    }
}
