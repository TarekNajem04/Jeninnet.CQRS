# Sagas

## Problem

A business process spans multiple messages and needs durable state, correlation, and compensating/follow-up actions.

## Packages

- `Jeninnet.CQRS.Sagas` (runtime)
- `Jeninnet.CQRS.Sagas.EntityFrameworkCore` (durable store)

## Typical setup

```powershell
dotnet add package Jeninnet.CQRS.Sagas --version 1.0.0-preview.2
dotnet add package Jeninnet.CQRS.Sagas.EntityFrameworkCore --version 1.0.0-preview.2
```

Define saga state and handlers/steps according to the package API, register the saga runtime, and use the EF Core store when state must survive restarts.

## Verification

- Send the starting event and confirm state transition.
- Send correlated follow-up events and confirm follow-up commands/notifications.
- Simulate restart and confirm durable saga state is restored (EF Core store).

## Limits and notes

- Sagas coordinate workflow; they should not become a dumping ground for domain logic.
- Correlation IDs must be stable and unique for the workflow instance.
- Timeouts and compensation paths need explicit tests.

## Links

- [Jeninnet.CQRS.Sagas](../packages/jeninnet-cqrs-sagas.md)
- [Jeninnet.CQRS.Sagas.EntityFrameworkCore](../packages/jeninnet-cqrs-sagas-entityframeworkcore.md)
