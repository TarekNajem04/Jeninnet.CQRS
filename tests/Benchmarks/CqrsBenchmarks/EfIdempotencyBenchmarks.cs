//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//
namespace Jeninnet.CQRS.Benchmarks;

/// <summary>
/// EF Core SQLite idempotency store: one read versus an upsert plus a read. The stored response is
/// small, so the benchmark measures the SQLite round trips and serializer overhead rather than
/// claim-check I/O.
/// </summary>
[MemoryDiagnoser]
[BenchmarkCategory("Durability")]
public class EfIdempotencyBenchmarks {
    private const string Key = "bench:idempotency";
    private string _file = null!;
    private EfIdempotencyStore _store = null!;

    [BenchmarkCancellation]
    public CancellationToken CancellationToken { get; set; }

    [GlobalSetup]
    public void Setup() {
        _file = Path.Combine(Path.GetTempPath(), $"cqrs-idempotency-bench-{Guid.NewGuid():N}.db");
        var options = new DbContextOptionsBuilder<IdempotencyDbContext>()
            .UseSqlite($"Data Source={_file}")
            .Options;
        var factory = new BenchDbContextFactory(options);

        using(var db = factory.CreateDbContext()) {
            db.Database.EnsureCreated();
        }

        _store = new EfIdempotencyStore(
            factory,
            Options.Create(new EfIdempotencyStoreOptions()),
            new JsonMessageSerializer(Options.Create(new JsonMessageSerializerOptions())),
            new ClaimCheckPolicy(Options.Create(new ClaimCheckOptions()), []));
        _store.StoreAsync(Key, "pong", default).GetAwaiter().GetResult();
    }

    [GlobalCleanup]
    public void Cleanup() {
        try {
            File.Delete(_file);
        }
        catch(IOException) {
            // A lingering SQLite handle keeps the temp file; it is outside the repo.
        }
    }

    [Benchmark(Baseline = true)]
    public Task<string?> GetExisting() => _store.GetAsync<string>(Key, default);

    [Benchmark]
    public async Task<string?> StoreAndGet() {
        await _store.StoreAsync(Key, "pong", default).ConfigureAwait(false);

        return await _store.GetAsync<string>(Key, default).ConfigureAwait(false);
    }
}
