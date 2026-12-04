# ADR-0004 — EF Core stores target net10.0 and net11.0

**Status:** Accepted (vendor-blocked for older TFMs) · **Date:** 2026-11-18 · **Updated:** 2026-12-04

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

## Revisit trigger

Revisit if Microsoft.EntityFrameworkCore ships a `netstandard2.0` asset, or if a deliberate
legacy-framework compatibility package is desired. Target review date: **2026-12-31**.
