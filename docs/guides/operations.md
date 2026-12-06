# Operate the outbox and dead letters

## Problem

A stuck message should be found, inspected, replayed, or purged without writing ad-hoc queries under
incident pressure. Destructive operations must be dry-run first and must leave an audit trail.

## Packages

- `Jeninnet.CQRS` — admin contracts (`IOutboxAdminStore`, `IDeadLetterAdminStore`,
  `IDeferredAdminStore`, `ISagaAdminStore`).
- `Jeninnet.CQRS.AspNetCore` — read-only operations dashboard, saga timeline, and JSON API.
- `Jeninnet.CQRS.Sagas` — saga timeline observer and in-memory store.
- `Jeninnet.CQRS.Idempotency.EntityFrameworkCore` — EF Core admin stores for outbox, dead letters,
  and deferred messages.
- `Jeninnet.CQRS.Sagas.EntityFrameworkCore` — EF Core saga admin and timeline stores.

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

## Read-only dashboard

The ASP.NET Core adapter ships an opt-in operations dashboard over the same admin stores:

```csharp
builder.Services.AddCqrsAdminDashboard(options => {
    options.PathPrefix = "/_cqrs/admin";
    options.EnableDeadLetterReplay = true;
});

app.MapCqrsAdminDashboard().RequireAuthorization("operations");
```

Open `/_cqrs/admin` for the HTML page. It lists the outbox, dead letters, deferred messages, and
sagas, and polls the JSON API every five seconds. The page has no external assets and sets a
restrictive content security policy.

Filters map to the admin contract: `tenant`, `type`, `status`, `correlation`, `newer-than`,
`older-than`, `limit`, and `offset`. Add `stuck=true` to the snapshot to keep only active sagas
older than `SagaStuckAfter` (ten minutes by default). Malformed dates and numbers return 400; the
limit is clamped to `MaxLimit`.

Safety defaults:

- The dashboard is loopback-only. Set `AllowRemote` only when the route group also requires
  authorization and sits behind a trusted proxy.
- Detail endpoints return `null` payloads. Set `AllowPayloadInspection` and pass
  `includePayload=true` to inspect one; sensitive headers stay redacted as `***`.
- Dead-letter replay is disabled. Set `EnableDeadLetterReplay` only after confirming the handler
  is idempotent; replay remains at-least-once.
- Unregistered stores list as empty; their detail endpoints return 501.
- Purge, cancel, reschedule, and mark-terminal are not exposed over HTTP. Use the CLI for those
  confirmed operations.

## Saga timeline

The dashboard's **Timeline** button shows one saga as ordered transitions, timeouts, reverse
compensation steps, and faults. Enable the recorder explicitly:

```csharp
builder.Services.AddCqrsSagaTimeline();      // bounded in-memory history
// or
builder.Services.AddCqrsEfSagaTimeline();    // durable SagaTimeline table
```

The JSON endpoint is
`GET /_cqrs/admin/api/sagas/timeline/{stateType}/{sagaId}`. It returns the current saga summary,
the chronological entries, `isTerminal`, `isStuck`, `stuckAfterSeconds`, and links to dead letters
whose keys contain the saga id. The timeline itself never mutates the saga.

`ISagaAdminCatalog` (registered by `AddCqrsSagas`) resolves simple or full state type names and
supplies terminal-state classification. The stuck filter excludes terminal states and scans at
most the newest 1000 saga rows, then applies the requested page size.

## Limits

- A replay can duplicate side effects; handlers must be idempotent.
- The in-memory audit sink is process-local; use a durable sink for compliance.
- The dashboard has no authentication model of its own; compose `RequireAuthorization` and keep
  `AllowRemote` off by default.
- The dashboard is not a replacement for Grafana, OpenTelemetry, or a production alerting system.
- The dashboard and timeline JSON use runtime serialization and are not part of the NativeAOT
  certification.
- Timeline history is bounded in memory (500 entries per saga by default) unless the EF timeline
  store is registered. The EF store trims the same bound per saga and cascades timeline rows when
  a saga is removed or archived.
- A stuck threshold is a triage hint, not proof of failure; inspect the timeline and the dead
  letters before marking a saga terminal.
