# Operate the outbox and dead letters

## Problem

A stuck message should be found, inspected, replayed, or purged without writing ad-hoc queries under
incident pressure. Destructive operations must be dry-run first and must leave an audit trail.

## Packages

- `Jeninnet.CQRS` — admin contracts (`IOutboxAdminStore`, `IDeadLetterAdminStore`,
  `IDeferredAdminStore`, `ISagaAdminStore`).
- `Jeninnet.CQRS.Idempotency.EntityFrameworkCore` — EF Core admin stores for outbox, dead letters,
  and deferred messages.
- `Jeninnet.CQRS.Sagas.EntityFrameworkCore` — EF Core saga admin store.

## Register

```csharp
builder.Services.AddCqrsEfDeferredDelivery(
    db => db.UseSqlite("Data Source=idempotency.db"));
builder.Services.AddCqrsEfNotificationOutbox(
    db => db.UseSqlite("Data Source=idempotency.db"));
builder.Services.AddCqrsEfAdministration();
```

For sagas:

```csharp
builder.Services.AddCqrsEfSagas<OrderSaga>(
    db => db.UseSqlite("Data Source=sagas.db"));
builder.Services.AddCqrsEfSagaAdministration();
```

The default audit sink is `InMemoryAdminAuditSink`. Replace `IAdminAuditSink` with a durable sink
before relying on the audit trail across process restarts.

## Safe replay

1. List with a narrow filter (`tenant`, `message-type`, `status`, `age`).
2. Inspect one row and confirm the payload and error.
3. Replay only when the handler is idempotent. Replay is at-least-once; it is not exactly-once.
4. Verify the row is gone or advanced and that the side effect happened once.
5. Check the audit record for actor, filter, time, and result.

```csharp
var deadLetters = provider.GetRequiredService<IDeadLetterAdminStore>();
var rows = await deadLetters.ListAsync(new AdminMessageFilter {
    TenantId = "acme",
    MessageType = "ReserveStock",
    Limit = 50,
});
var result = await deadLetters.ReplayAsync("on-call", rows[0].Key);
```

## Safe purge

The default is a dry run. Destructive execution requires `Confirm = true`; otherwise the store
throws and still writes a failed audit record.

```csharp
var options = new AdminPurgeOptions { DryRun = true };
var preview = await outbox.PurgeAsync("on-call", filter, options);

// After reviewing preview.Matched:
var purge = new AdminPurgeOptions { DryRun = false, Confirm = true, BatchSize = 500 };
var result = await outbox.PurgeAsync("on-call", filter, purge);
```

Batch purges keep the transaction small. Never purge rows that are leased by an active relay unless
the relay is stopped.

## Filters and privacy

- `TenantId` and `MessageType` are applied in SQL.
- Date and time-derived status filters run in memory on SQLite because the provider cannot translate
  `DateTimeOffset` comparisons; SQL Server can push them down later without changing the contract.
- Header values are redacted by `AdminHeaderRedaction`: authorization, cookies, tokens, secrets,
  passwords, API keys, credentials, and connection strings become `***`.
- Payloads are returned only from `GetAsync`; list rows carry a short preview.

## Limits

- There is no web UI in this preview.
- A replay can duplicate side effects; handlers must be idempotent.
- The in-memory audit sink is process-local; use a durable sink for compliance.
