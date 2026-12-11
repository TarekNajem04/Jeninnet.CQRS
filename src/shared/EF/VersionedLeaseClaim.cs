//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//
using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;

namespace Jeninnet.CQRS.Durability.EntityFrameworkCore;

/// <summary>
/// Optimistic lease claim shared by the outbox and saga stores. The version predicate makes the
/// update a compare-and-set so two workers cannot claim the same row.
/// </summary>
internal static class VersionedLeaseClaim {
    internal static Task<int> ClaimAsync<T, TVersion, TLease>(
        IQueryable<T> query,
        LeaseClaim<TVersion, TLease> claim,
        CancellationToken cancellationToken)
        where T : class {
        var parameter = Expression.Parameter(typeof(T), "record");
        var predicate = Expression.Lambda<Func<T, bool>>(
            Expression.AndAlso(
                Expression.AndAlso(
                    Expression.Equal(Expression.Property(parameter, "TenantId"), Expression.Constant(claim.TenantId)),
                    Expression.Equal(Expression.Property(parameter, "Key"), Expression.Constant(claim.Key))),
                Expression.Equal(Expression.Property(parameter, "Version"), Expression.Constant(claim.Version, typeof(TVersion)))),
            parameter);

        var leaseOwner = Expression.Lambda<Func<T, string>>(Expression.Property(parameter, "LeaseOwner"), parameter);
        var leaseExpires = Expression.Lambda<Func<T, TLease>>(Expression.Property(parameter, "LeaseExpiresAtUtc"), parameter);
        var recordVersion = Expression.Lambda<Func<T, TVersion>>(Expression.Property(parameter, "Version"), parameter);

        return query
            .Where(predicate)
            .ExecuteUpdateAsync(
                setters => setters
                    .SetProperty(leaseOwner, claim.Owner)
                    .SetProperty(leaseExpires, claim.LeaseExpiresAtUtc)
                    .SetProperty(recordVersion, claim.NextVersion),
                cancellationToken);
    }
}

/// <summary>One compare-and-set lease claim.</summary>
internal readonly record struct LeaseClaim<TVersion, TLease>(
    string TenantId,
    string Key,
    TVersion Version,
    TVersion NextVersion,
    string Owner,
    TLease LeaseExpiresAtUtc);
