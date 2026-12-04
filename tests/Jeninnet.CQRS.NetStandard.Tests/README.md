# Jeninnet.CQRS.NetStandard.Tests

`Jeninnet.CQRS.NetStandard.Tests` validates the repository's `netstandard2.0` compatibility story.
It protects consumers that depend on netstandard2.0 assets from modern-framework-only regressions.

## Purpose

Compatibility targets are easy to break accidentally when newer APIs are introduced. This project
provides executable evidence that the supported netstandard2.0 surface still compiles and behaves as
expected.

## What This Project Covers

- Tests around netstandard2.0-targeted contracts/fixtures.
- Compatibility-sensitive behavior that must remain valid when consumed from modern test runtimes.
- Regression protection for API surface decisions documented by ADRs/build configuration.

## What This Project Does Not Cover

- Full runtime behavior of every package.
- Provider-specific transport/storage integrations.
- NativeAOT publish checks (covered by AOT smoke sample/tests where applicable).

## How To Run

```powershell
dotnet test --project tests/Jeninnet.CQRS.NetStandard.Tests/Jeninnet.CQRS.NetStandard.Tests.csproj -c Release
```

## Relationships

- Uses `tests/Jeninnet.CQRS.NetStandard.Contracts` as a compatibility fixture.
- Complements package-specific tests by checking the down-level target boundary.
- Related to build/TFM policy in `Directory.Build.props` and ADRs under `docs/adr/`.

## Quality Notes

- When a `netstandard2.0` limitation is intentional, document it (ADR/docs) and test the intended
  behavior.
- Do not hide compatibility gaps with broad `#if` blocks unless the behavior is equivalent.
- Prefer clear failure messages that point to the unsupported API/target.
