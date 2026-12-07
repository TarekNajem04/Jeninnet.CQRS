# Benchmarks

Measured dispatch, resilience, caching, deferred-delivery, and EF Core store costs. A benchmark
is a test with a threshold: CI runs the dispatch fast set and fails on a **20% regression** in
allocated bytes or in the baseline-relative time ratio.

## Published numbers

Captured on Windows 10.0.26300 with .NET 11.0.0 using the default BenchmarkDotNet job
(`warmupCount: 5`, `iterationCount: 10` for dispatch). Medians; allocations are managed bytes per
operation including the handler's `Task`.

| Scenario | Median | Allocated |
|---|---:|---:|
| Bare handler dispatch (`CommandDispatcher`) | 1,059 ns | 584 B |
| Dispatch with four pipeline behaviors | 1,592 ns (1.50× bare) | 1,392 B |
| Retry path, one failure then success | 19.03 µs | 1,872 B |
| In-memory cache hit (`CachingBehavior`) | 58.6 ns | 72 B |
| In-memory deferred stage + complete | 297 ns | 160 B |
| EF Core SQLite deferred stage + list + complete | 6.23 ms | 178,794 B |
| In-memory outbox stage + complete | 397 ns | 328 B |
| In-memory outbox stage + lease + complete | 815 ns (2.05×) | 1,232 B |
| EF Core SQLite outbox stage + complete | 4.89 ms | 136,617 B |
| EF Core SQLite outbox stage + lease + complete | 7.43 ms (1.53×) | 256,308 B |
| EF Core SQLite idempotency get | 271 µs | 60,265 B |
| EF Core SQLite idempotency store + get | 2.70 ms (9.96×) | 138,841 B |
| Endpoint metadata find by message type | 11.5 ns | 0 B |
| Endpoint metadata get by endpoint name | 13.2 ns (1.14×) | 0 B |

Absolute medians are a snapshot, not an SLA: compare ratios and allocations. The baseline file
is `docs/benchmarks/baseline.json`; a run writes the same schema to
`docs/benchmarks/current.json` (or `BENCHMARK_OUTPUT`).

## Running

```powershell
# Full broker-free suite (several minutes; dispatch uses 10 iterations)
dotnet run --project tests/Benchmarks/CqrsBenchmarks -c Release -- --filter "*"

# Quick reproduction (3 warmups / 3 iterations; wider variance by design)
dotnet run --project tests/Benchmarks/CqrsBenchmarks -c Release -- --filter "*" --job short

# CI fast sets: dispatch, then in-memory outbox + endpoint metadata
dotnet run --project tests/Benchmarks/CqrsBenchmarks -c Release -- --filter "*Dispatch*"
dotnet run --project tests/Benchmarks/CqrsBenchmarks -c Release -- --anyCategories FastDurability

# EF durability suites are on-demand because SQLite writes dominate the run
dotnet run --project tests/Benchmarks/CqrsBenchmarks -c Release -- --anyCategories Durability
```

BenchmarkDotNet 0.16 is still a preview because the 0.15 line does not recognize the .NET 11
runtime. The suite targets `net11.0` and uses the EF Core SQLite store.

## Broker-dependent suite

The RabbitMQ publish benchmark lives in
[`tests/Benchmarks/BrokerBenchmarks`](https://github.com/TarekNajem04/Jeninnet.CQRS/tree/main/tests/Benchmarks/BrokerBenchmarks)
and is disabled by default. With a broker you own:

```powershell
$env:CQRS_BENCHMARK_RABBITMQ = "1"
dotnet run --project tests/Benchmarks/BrokerBenchmarks -c Release
```

Without the variable, or when the host/port is unreachable, the program prints a skip message and
exits `0`. It is not part of the CI fast set and does not start a container or cloud resource.

## CI gate

`scripts/benchmarks/compare.ps1` compares every benchmark present in both files:

- **Allocated bytes** must not exceed baseline × 1.20.
- **Ratio to the class baseline** must not exceed baseline × 1.20. The ratio is
  hardware-independent, which is why absolute nanoseconds are not compared across machines.
- Missing benchmark: ignored when the current run is a filtered fast set; an empty intersection
  fails, so a broken suite cannot pass silently.

The CI benchmark job runs two fast sets under a 20-minute timeout:

1. Dispatch (`--filter "*Dispatch*"`) against `baseline.linux.json`.
2. In-memory outbox and endpoint metadata (`--anyCategories FastDurability`) against
   `baseline.fast.json`.

The EF outbox and EF idempotency suites are categorized `Durability` and stay on-demand because
SQLite write latency is noisy and long on shared runners. Their results are still checked into
`baseline.json` and can be compared locally with the same script. The broker suite is separate and
skips cleanly. Keep the relevant baseline updated when a change intentionally moves the numbers,
and call that out in the PR.

The baseline files record the capture machine for reference, but the gate compares allocated bytes
and class-relative ratios only. Those are portable across the Windows and Linux runners; absolute
nanoseconds are not compared.

## What these numbers mean

These are microbenchmarks of framework-owned paths. They are useful for detecting accidental
allocations, pipeline overhead, and store round-trip regressions. They are not end-to-end capacity
numbers: broker latency, database contention, serialization choices, handler work, and deployment
topology dominate real throughput. Do not convert a single-run median into a marketing claim.

