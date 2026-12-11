//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//
using System.Linq.Expressions;

namespace Jeninnet.CQRS.Idempotency.EntityFrameworkCore.Administration;

/// <summary>Shared filter composition for the read-only EF admin stores.</summary>
internal static class AdminQueryFilter {
    internal static IQueryable<T> Apply<T>(
        IQueryable<T> query,
        AdminMessageFilter filter,
        Expression<Func<T, string>> tenant,
        Expression<Func<T, string>> messageType,
        Expression<Func<T, string>> key) {
        if(!string.IsNullOrWhiteSpace(filter.TenantId)) {
            query = query.Where(BuildEquals(tenant, filter.TenantId));
        }

        if(!string.IsNullOrWhiteSpace(filter.MessageType)) {
            query = query.Where(BuildContains(messageType, filter.MessageType));
        }

        if(!string.IsNullOrWhiteSpace(filter.CorrelationId)) {
            query = query.Where(BuildContains(key, filter.CorrelationId));
        }

        return query;
    }

    private static Expression<Func<T, bool>> BuildEquals<T>(Expression<Func<T, string>> selector, string value) {
        var body = Expression.Equal(selector.Body, Expression.Constant(value, typeof(string)));

        return Expression.Lambda<Func<T, bool>>(body, selector.Parameters);
    }

    private static Expression<Func<T, bool>> BuildContains<T>(Expression<Func<T, string>> selector, string value) {
        var body = Expression.Call(
            selector.Body,
            nameof(string.Contains),
            Type.EmptyTypes,
            Expression.Constant(value, typeof(string)));

        return Expression.Lambda<Func<T, bool>>(body, selector.Parameters);
    }
}
