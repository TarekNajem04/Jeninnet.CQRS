# Jeninnet.CQRS.NetStandard.Contracts

`Jeninnet.CQRS.NetStandard.Contracts` is a small contract fixture project targeting
`netstandard2.0`. It exists to make the netstandard2.0 compatibility surface concrete.

## Purpose

Some packages in this repository ship a `netstandard2.0` asset. This project provides a compile
target that represents that compatibility boundary, so tests can detect accidental API or
dependency drift.

## What This Project Contains

- Minimal contract/reference code compiled for `netstandard2.0`.
- A stable place to add fixtures that represent "this must compile/usefully exist on
  netstandard2.0".

## What This Project Does Not Contain

- No runtime test suite.
- No production package logic.
- No modern-framework-only API usage.

## How To Use

This project is primarily consumed by `Jeninnet.CQRS.NetStandard.Tests` and by solution builds.
Build it directly when validating compatibility:

```powershell
dotnet build tests/Jeninnet.CQRS.NetStandard.Contracts/Jeninnet.CQRS.NetStandard.Contracts.csproj -c Release
```

## Relationships

- Supports the netstandard2.0 compatibility promise of core contracts/packages.
- Used as a fixture by `tests/Jeninnet.CQRS.NetStandard.Tests`.
- Related to `src/Jeninnet.CQRS.Polyfills`, which supplies source-level compatibility helpers.

## Quality Notes

- Keep it small and intentional; do not turn it into a dumping ground.
- Add only fixtures that represent real compatibility expectations.
- If a netstandard2.0 scenario is removed by design, update this project and the ADR/docs.
