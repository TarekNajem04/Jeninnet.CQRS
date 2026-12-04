# Jeninnet.CQRS.Sagas.Tests

`Jeninnet.CQRS.Sagas.Tests` verifies the in-memory saga runtime and orchestration behavior in
`Jeninnet.CQRS.Sagas`.

## Purpose

Sagas coordinate long-running business workflows through messages and state transitions. This
project ensures the saga engine behaves predictably: events are correlated, state changes are
applied, follow-up actions are dispatched, and failures/timeouts are observable.

## What This Project Covers

- Saga dispatch and state transition behavior.
- Event correlation and handler routing.
- Timeout and scheduling-related saga behavior.
- Routing slip/compensation-related behavior where supported.
- Saga observers, diagnostics, and health-related integration points exposed by the package.
- In-memory store/runtime scenarios that do not require EF Core.

## What This Project Does Not Cover

- EF Core persistence specifics (covered by `Jeninnet.CQRS.Sagas.EntityFrameworkCore.Tests`).
- Broker transport adapters.
- End-user sample applications.

## How To Run

```powershell
dotnet test --project tests/Jeninnet.CQRS.Sagas.Tests/Jeninnet.CQRS.Sagas.Tests.csproj -c Release
```

## Relationships

- Test target: `src/Jeninnet.CQRS.Sagas`.
- Complements saga persistence tests and shared saga contracts under `tests/shared/`.
- Uses core CQRS runtime components to exercise realistic orchestration flows.

## Quality Notes

- Prefer readable scenario-style tests: given state + event, then expected transition/action.
- Keep time-dependent tests deterministic (fake clocks/time control where available).
- When adding a saga feature, test both the happy path and the failure/timeout path.
