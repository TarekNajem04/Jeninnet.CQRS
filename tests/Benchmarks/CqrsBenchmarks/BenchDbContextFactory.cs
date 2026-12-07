//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//
namespace Jeninnet.CQRS.Benchmarks;

/// <summary>
/// Opens short-lived <see cref="IdempotencyDbContext"/> instances for the SQLite-backed
/// durability benchmarks. The real store does the same through its registered factory.
/// </summary>
internal sealed class BenchDbContextFactory(DbContextOptions<IdempotencyDbContext> options) : IDbContextFactory<IdempotencyDbContext> {
    public IdempotencyDbContext CreateDbContext() => new(options);

    public Task<IdempotencyDbContext> CreateDbContextAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult(CreateDbContext());
}
