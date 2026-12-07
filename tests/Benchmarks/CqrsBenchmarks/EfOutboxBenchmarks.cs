//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//
namespace Jeninnet.CQRS.Benchmarks;

/// <summary>
/// EF Core SQLite outbox: stage plus direct completion versus stage plus the durable relay
/// lease/complete handshake. Both paths delete the row, so the table stays at one transient row.
/// </summary>
[MemoryDiagnoser]
[BenchmarkCategory("Durability")]
public class EfOutboxBenchmarks {
    private const string Owner = "bench";
    private string _file = null!;
    private EfOutboxStore _store = null!;
    private DeferredEnvelope<Ping> _envelope = null!;

    [BenchmarkCancellation]
    public CancellationToken CancellationToken { get; set; }

    [GlobalSetup]
    public void Setup() {
        _file = Path.Combine(Path.GetTempPath(), $"cqrs-outbox-bench-{Guid.NewGuid():N}.db");
        var options = new DbContextOptionsBuilder<IdempotencyDbContext>()
            .UseSqlite($"Data Source={_file}")
            .Options;
        var factory = new BenchDbContextFactory(options);

        using(var db = factory.CreateDbContext()) {
            db.Database.EnsureCreated();
        }

        _store = new EfOutboxStore(
            factory,
            new JsonMessageSerializer(Options.Create(new JsonMessageSerializerOptions())),
            new ClaimCheckPolicy(Options.Create(new ClaimCheckOptions()), []));
        _envelope = new DeferredEnvelope<Ping>(new Ping("bench"), DateTimeOffset.UtcNow, null);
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
    public async Task StageAndComplete() {
        var key = await _store.StageAsync(_envelope, default).ConfigureAwait(false);
        await _store.CompleteAsync(key, default).ConfigureAwait(false);
    }

    [Benchmark]
    public async Task StageLeaseAndComplete() {
        var now = DateTimeOffset.UtcNow;
        var key = await _store.StageAsync(_envelope, default).ConfigureAwait(false);
        _ = await _store.LeaseAsync(Owner, 1, TimeSpan.FromSeconds(30), now, default).ConfigureAwait(false);
        await _store.CompleteLeaseAsync(key, Owner, now, default).ConfigureAwait(false);
    }

    public sealed record Ping(string Name) : ICommand;
}
