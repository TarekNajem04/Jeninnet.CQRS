# Jeninnet.CQRS.Sagas.EntityFrameworkCore.Tests

`Jeninnet.CQRS.Sagas.EntityFrameworkCore.Tests` verifies the EF Core persistence implementation for
Jeninnet sagas.

## Purpose

Saga state is long-lived business process state. When persistence is involved, correctness means
more than "it saves": state transitions must be durable, concurrency must be safe, and repository
behavior must match the saga runtime's contract. This project protects those guarantees.

## What This Project Covers

- EF Core saga store/repository behavior.
- Persistence and reload of saga state.
- Concurrency/conflict handling where the store contract requires it.
- Retention/archive-related saga storage behavior exposed by the EF Core package.
- Conformance with shared saga contract expectations used by saga tests.

## What This Project Does Not Cover

- In-memory saga runtime semantics (covered by `Jeninnet.CQRS.Sagas.Tests`).
- Transport delivery mechanics.
- General EF Core idempotency/outbox stores (covered by idempotency EF Core tests).

## How To Run

```powershell
dotnet test --project tests/Jeninnet.CQRS.Sagas.EntityFrameworkCore.Tests/Jeninnet.CQRS.Sagas.EntityFrameworkCore.Tests.csproj -c Release
```

## Relationships

- Test target: `src/Jeninnet.CQRS.Sagas.EntityFrameworkCore`.
- Reuses shared saga contract patterns from `tests/shared/Jeninnet.CQRS.Sagas.Contracts`.
- Complements `Jeninnet.CQRS.Sagas.Tests`, which focuses on orchestration/runtime behavior.

## Quality Notes

- Use isolated database state per test to avoid cross-test interference.
- Assert both persisted state and observable saga behavior when a scenario crosses the persistence
  boundary.
- Keep concurrency tests explicit; do not rely on timing accidents.
