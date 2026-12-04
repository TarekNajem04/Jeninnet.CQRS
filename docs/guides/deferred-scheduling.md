# Deferred and Scheduled Messages

## Problem

Some work must run later (delay, retry window, recurring schedule) without losing the message on restart.

## Packages

- `Jeninnet.CQRS` (deferred/scheduling abstractions)
- `Jeninnet.CQRS.Idempotency.EntityFrameworkCore` (durable deferred store/scheduler)

## Typical setup

Use the in-memory deferred path for local/dev scenarios. Use EF Core durable deferred delivery/scheduler for restart-safe behavior.

```csharp
builder.Services.AddCqrsEfDeferredDelivery(db => db.UseSqlite("Data Source=app.db"));
```

## Verification

- Schedule/defer a message.
- Restart the process before due time.
- Confirm the message executes after restart when due.

## Limits and notes

- Command type resolution must be stable for durable replay.
- Use claim-check for large payloads where configured.
- Recurring schedules need explicit timezone/overlap rules.

## Links

- [Core package](../packages/jeninnet-cqrs.md)
- [EF Core durable stores](../packages/jeninnet-cqrs-idempotency-entityframeworkcore.md)
