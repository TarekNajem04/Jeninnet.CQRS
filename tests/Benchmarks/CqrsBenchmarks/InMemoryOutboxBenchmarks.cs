//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//
namespace Jeninnet.CQRS.Benchmarks;

/// <summary>
/// In-memory outbox: stage plus direct completion versus stage plus the relay lease/complete
/// handshake. Both paths remove the staged row, so the store does not grow between operations.
/// </summary>
[MemoryDiagnoser]
[BenchmarkCategory("FastDurability")]
public class InMemoryOutboxBenchmarks {
    private const string Owner = "bench";
    private InMemoryOutboxStore _store = null!;
    private DeferredEnvelope<Ping> _envelope = null!;

    [BenchmarkCancellation]
    public CancellationToken CancellationToken { get; set; }

    [GlobalSetup]
    public void Setup() {
        _store = new InMemoryOutboxStore();
        _envelope = new DeferredEnvelope<Ping>(new Ping("bench"), DateTimeOffset.UtcNow, null);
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
