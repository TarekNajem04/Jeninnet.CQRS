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

## Durable follow-up effects

The shipped in-memory and EF stores implement `ISagaEffectStore`: the state transition and every
follow-up command, notification, and schedule are written as one durable unit. `SagaEffectDispatcher`
leases committed effects, retries failures with backoff, and recovers the crash window without the
original event. Delivery is at-least-once, so handlers must be idempotent. Tune the pump with
`SagaOptions.DispatchEffectsImmediately`, `EffectMaxAttempts`, and the related effect options. A row
that exhausts its attempts stays in the table with its last error and a terminal marker for
operator inspection.

## Verification

- Send the starting event and confirm state transition.
- Send correlated follow-up events and confirm follow-up commands/notifications.
- Simulate restart and confirm durable saga state is restored (EF Core store).
- Stop the host after the state save but before the effect pump runs; restart and confirm the
  pending effect is delivered and its row is completed.

## Timeline and stuck triage

Enable the optional observer to keep an ordered history per saga:

```csharp
builder.Services.AddCqrsSagas<OrderSaga>();
builder.Services.AddCqrsSagaTimeline();      // bounded in-memory history
// or
builder.Services.AddCqrsEfSagaTimeline();    // durable SagaTimeline table
```

The timeline records transitions, declared timeouts, reverse compensation steps, and faults.
`ISagaTimelineStore.ListAsync` returns the entries in order; `SagaTimelineOptions` bounds the
in-memory and EF retention per saga (500 by default). The operations dashboard exposes the same
history at `/_cqrs/admin/api/sagas/timeline/{stateType}/{sagaId}` and can filter the saga list with
`stuck=true`, using `ISagaAdminCatalog` to exclude terminal states and
`CqrsAdminOptions.SagaStuckAfter` (ten minutes by default).

## Operator actions

A machine may declare `RetryAction`, `TerminateAction`, and `CompensateAction` operations. The
operations dashboard and CLI execute only these declarations; they never edit state JSON. Enable
the HTTP surface with `CqrsAdminOptions.EnableSagaActions`; every attempt is audited, duplicate or
concurrent actions are rejected through a durable claim, and terminal sagas reject all actions. See
the [operations guide](operations.md#saga-operational-actions) for the safe procedure and endpoint
shape.

## Limits and notes

- Sagas coordinate workflow; they should not become a dumping ground for domain logic.
- Correlation IDs must be stable and unique for the workflow instance.
- The tenant id is part of the saga key; resolve the tenant and open `ITenantContext.BeginScope`
  before publishing the event, otherwise the row is stored under the empty tenant.
- Timeouts and compensation paths need explicit tests.
- Timeline history is diagnostic, not an event-sourcing log. Use a durable outbox or an external
  event store when the history is a business record; see
  [ADR-0018](../adr/ADR-0018-event-sourcing-boundary.md).
- The in-memory timeline resets on restart; register the EF timeline store when operators must
  diagnose a saga after a redeploy.

## Links

- [Jeninnet.CQRS.Sagas](../packages/jeninnet-cqrs-sagas.md)
- [Jeninnet.CQRS.Sagas.EntityFrameworkCore](../packages/jeninnet-cqrs-sagas-entityframeworkcore.md)
- [NServiceBus, Rebus, and CAP migration guide](migration-nservicebus-rebus-cap.md)
