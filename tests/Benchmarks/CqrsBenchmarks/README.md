# Jeninnet.CQRS.Benchmarks (CqrsBenchmarks)

`CqrsBenchmarks` is the BenchmarkDotNet harness for the hot execution paths in Jeninnet.CQRS.
It measures runtime behavior that is too performance-sensitive to evaluate by code review alone.

The project exists to answer concrete questions: does a change add allocations to dispatch, does a
pipeline change slow handler execution, how expensive are outbox, deferred, idempotency, endpoint,
or store access, and does an EF-backed path behave acceptably compared with its in-memory baseline?

## Purpose

Functional tests prove correctness. Benchmarks provide evidence about cost. This project protects
the library from accidental performance regressions in code paths that run for every command,
query, notification, or scheduled/deferred operation.

## What This Project Contains

Benchmark scenarios built with BenchmarkDotNet, including areas such as:

- Dispatch throughput and allocations.
- Pipeline and behavior overhead.
- Caching paths.
- Deferred delivery and outbox store operations (in-memory and EF Core variants).
- EF Core idempotency behavior.
- Endpoint metadata resolution.
- Serialization and versioning-related runtime costs where applicable.

The broker-dependent RabbitMQ publish suite lives in `../BrokerBenchmarks` because it must skip
cleanly when no broker is available.

The exact benchmark classes evolve with the product; new benchmarks should be added when a feature
introduces a measurable hot path or when a regression needs a repeatable reproduction.

## What This Project Does Not Contain

- No correctness assertions for business behavior. Those belong in test projects.
- No production runtime code.
- No broker setup. The broker suite is a separate, environment-gated project.

CI runs the dispatch and in-memory fast durability sets with the 20% allocation/ratio gate. EF
durability and broker suites are on-demand evidence; see
[`docs/benchmarks/README.md`](../../../docs/benchmarks/README.md).

## When To Use It

Run these benchmarks when you:

- Change the broker, pipeline, registration, caching, deferred delivery, or serialization hot path.
- Evaluate an optimization and need before/after evidence.
- Investigate an allocation or latency regression.

Do not add a benchmark for code that is not performance-sensitive or cannot be measured reliably.

## How To Run

Run from the repository root:

```powershell
dotnet run -c Release --project tests/Benchmarks/CqrsBenchmarks/CqrsBenchmarks.csproj
```

For focused runs, use BenchmarkDotNet filters (for example `--filter *DeferredStore*`) or categories
(for example `--anyCategories FastDurability` or `--anyCategories Durability`), and prefer a Release
build on an otherwise quiet machine.

## Relationships

- References core CQRS packages and selected feature packages needed by the scenarios (for example
  caching, resilience, EF Core idempotency/deferred store).
- Complements functional tests: tests answer "is it correct?"; benchmarks answer "what does it
  cost?".
- Works alongside `RegistrationBenchmarks`, which focuses specifically on handler registration.

## Quality Notes

- Keep benchmarks deterministic and representative of real usage.
- Measure one variable at a time when diagnosing a regression.
- Avoid hidden setup costs inside measured methods unless the setup is intentionally part of the
  scenario.
- Treat benchmark results as input to a decision, not as marketing numbers.
