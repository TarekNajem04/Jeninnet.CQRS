# ADR-0004 — EF Core stores target net10.0 and net11.0

**Status:** Accepted (vendor-blocked for older TFMs) · **Date:** 2026-11-18 · **Updated:** 2026-12-11

## Context

`Jeninnet.CQRS.Idempotency.EntityFrameworkCore` and `Jeninnet.CQRS.Sagas.EntityFrameworkCore`
depend on Microsoft.EntityFrameworkCore. EF Core 11 ships a `net11.0` asset only, and EF Core 10
ships a `net10.0` asset. EF Core does not provide a `netstandard2.0` or `net462` asset.

## Decision

Multi-target both EF Core packages for `net10.0;net11.0` and select the EF Core package version by
target framework (`10.0.x` for `net10.0`, `11.0.x` for `net11.0`). Do not add a legacy EF Core
major or an alternate persistence stack inside these packages. `netstandard2.0` and `net462` remain
unsupported for these packages; see ADR-0006.

## Consequences

- Durable stores (idempotency, deferred, outbox, dead letters, request inbox, scheduler) and EF
  saga persistence are available on `net10.0` and `net11.0`.
- The in-memory equivalents remain available on all supported TFMs, including netstandard2.0 and
  net462.
- Hosts needing durable stores on older frameworks can implement the port interfaces against
  their own database and register them through DI.

## Dependency pin (2026-12-11)

- `net10.0`: Microsoft.EntityFrameworkCore / Relational / Sqlite / SqlServer **10.0.16** — the latest
  10.x line and the only line that ships a `net10.0` asset. EF Core 11.0.1 ships `lib/net11.0`
  only; NuGet rejects it for a `net10.0` target.
- `net11.0`: the same four packages on **11.0.1** — the latest 11.x line.
- The split is intentional and is recorded in `Directory.Packages.props`; do not replace it with a
  single version. `CQRS-160` is the dependency-watch task for the next EF Core 11.x release.

## Revisit trigger

Revisit if Microsoft.EntityFrameworkCore 11.x ships a `net10.0` asset, if EF Core ships a
`netstandard2.0` asset, or if a deliberate legacy-framework compatibility package is desired.
Target review date: **2027-03-31**.
