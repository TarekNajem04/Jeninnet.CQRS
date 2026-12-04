# Jeninnet.CQRS.Benchmarks (RegistrationBenchmarks)

`RegistrationBenchmarks` measures the cost of CQRS handler registration. Registration is not on the
per-message hot path, but it affects startup time, AOT/trimming choices, and the value of the
source-generated registration path.

## Purpose

Jeninnet.CQRS supports both reflection-based and source-generated registration. This project makes
that tradeoff visible. It helps maintainers detect accidental startup regressions and validate that
source-generated registration remains a meaningful improvement.

## What This Project Contains

BenchmarkDotNet scenarios for registration flows, such as:

- Reflection-based handler discovery/registration.
- Source-generated registration.
- Comparative scenarios that isolate registration overhead from dispatch overhead.

The scenarios target modern TFMs (`net10.0;net11.0`) to match the supported runtime/tooling used by
the benchmark harness.

## What This Project Does Not Contain

- No functional verification of handler correctness.
- No dispatch/runtime throughput benchmarks (those belong in `CqrsBenchmarks`).
- No production package code.

## When To Use It

Run these benchmarks when you:

- Change `AddCqrs`, source-generator registration output, or reflection registration.
- Add new registration features (for example validation/registration diagnostics).
- Need evidence for startup-cost decisions.

## How To Run

```powershell
dotnet run -c Release --project tests/Benchmarks/RegistrationBenchmarks/RegistrationBenchmarks.csproj
```

Use BenchmarkDotNet filters to run a specific registration scenario when you are iterating.

## Relationships

- References `Jeninnet.CQRS` and `Jeninnet.CQRS.Generators`.
- Complements `CqrsBenchmarks`: this project focuses on startup/registration, while
  `CqrsBenchmarks` focuses on steady-state execution.

## Quality Notes

- Keep registration inputs realistic (representative handler counts and assembly shapes).
- Compare like with like: same handler set, same environment, same build configuration.
- Record the question the benchmark answers before adding a new case.
