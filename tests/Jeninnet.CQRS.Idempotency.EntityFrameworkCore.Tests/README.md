# Jeninnet.CQRS.Idempotency.EntityFrameworkCore.Tests

`Jeninnet.CQRS.Idempotency.EntityFrameworkCore.Tests` verifies the EF Core-backed durable stores in
`Jeninnet.CQRS.Idempotency.EntityFrameworkCore`.

## Purpose

Durable idempotency and deferred-delivery infrastructure must be correct under concurrency,
restarts, and partial failure. This project provides evidence that the EF Core implementation
preserves the runtime's durability guarantees.

## What This Project Covers

- Idempotency store behavior (store/read/expiry/concurrency expectations).
- Execution lease behavior used to prevent concurrent duplicate execution.
- EF Core persistence mappings and store semantics for the package's durable entities.
- Integration-style scenarios using EF Core providers suitable for tests (including SQLite-based
  scenarios where applicable).

## What This Project Does Not Cover

- In-memory store behavior (covered by core/runtime tests).
- Broker transport behavior.
- Saga persistence (covered by `Jeninnet.CQRS.Sagas.EntityFrameworkCore.Tests`).

## How To Run

```powershell
dotnet test --project tests/Jeninnet.CQRS.Idempotency.EntityFrameworkCore.Tests/Jeninnet.CQRS.Idempotency.EntityFrameworkCore.Tests.csproj -c Release
```

## Relationships

- Test target: `src/Jeninnet.CQRS.Idempotency.EntityFrameworkCore`.
- Exercises the durable-store contracts expected by the core runtime and idempotency behaviors.
- Complements `Jeninnet.CQRS.Tests` and `Jeninnet.CQRS.IntegrationTests` by focusing on EF Core
  persistence specifics.

## Quality Notes

- Prefer deterministic database setups; isolate state per test.
- Cover concurrency and lease-expiry edge cases explicitly.
- When changing schema or persistence behavior, update migration/README guidance in the package.
