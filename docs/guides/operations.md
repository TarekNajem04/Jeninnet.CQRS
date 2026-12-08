# Operate the outbox and dead letters

## Problem

A stuck message should be found, inspected, replayed, or purged without writing ad-hoc queries under
incident pressure. Destructive operations must be dry-run first and must leave an audit trail.

## Packages

- `Jeninnet.CQRS` — admin contracts (`IOutboxAdminStore`, `IDeadLetterAdminStore`,
  `IDeferredAdminStore`, `IInboxAdminStore`, `ISchedulerAdminStore`, `IJobAdminStore`,
  `ISagaAdminStore`).
- `Jeninnet.CQRS.AspNetCore` — operations dashboard with read-only views, an opt-in audited saga action API, saga timeline, and JSON API.
- `Jeninnet.CQRS.Sagas` — saga timeline observer and in-memory store.
- `Jeninnet.CQRS.Idempotency.EntityFrameworkCore` — EF Core admin stores for outbox, dead letters,
  deferred messages, inbox rows, schedules, and jobs.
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

The saga store commits the state and its outgoing effects in `SagaEffects`; the hosted effect pump
retries them. Inspect rows with `FailedAtUtc IS NOT NULL` after a Critical `SagaEffectTerminal` log.
They are retained for reconciliation but are no longer retried. Delivery is at-least-once.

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

## Saga operational actions

Saga actions are opt-in and machine-declared. The admin layer never edits state JSON or invents a
generic retry:

```csharp
public sealed class OrderSaga : SagaStateMachine<OrderSagaState, OrderEvent> {
    protected override void Configure() {
        // ... transitions and compensations ...

        RetryAction(
            "retry",
            state => new ReserveStock(state.OrderId),
            allowedState: "AwaitingPayment",
            description: "Re-publish the reservation command.");

        CompensateAction("compensate", "Faulted");
        TerminateAction("terminate", "Faulted");
    }
}
```

Enable the dashboard endpoints explicitly:

```csharp
builder.Services.AddCqrsAdminDashboard(options => {
    options.EnableSagaActions = true; // default false
});
```

- `RetryAction` dispatches a declared command/notification; the command must be idempotent.
- `TerminateAction` writes a state that the machine already declared terminal.
- `CompensateAction` runs the declared compensation stack in reverse, then writes a terminal state;
  machines without compensation steps reject the declaration at startup.
- The action name is claimed in `SagaProgress` before any side effect. A duplicate action, a
  concurrent claim, an action outside its `allowedState`, or any action on a terminal saga is
  rejected without replaying the work.
- A claim is durable. If a declared retry message or a compensation step fails after the claim,
  the same action is not replayed; inspect the fault and use another declared action (for example
  terminate) to close the saga. This deliberately favors double-compensation safety over
  automatic recovery loops.
- Every attempt writes an `AdminAuditRecord` with actor, store `saga`, operation
  `action:{name}`, target `{stateType}/{sagaId}`, matched/affected counts, result, and error. The
  record never contains a payload.
- `GET /_cqrs/admin/api/sagas/{stateType}/{sagaId}/actions` lists declared actions;
  `POST /_cqrs/admin/api/sagas/{stateType}/{sagaId}/actions/{action}` executes one. Both return 403
  while `EnableSagaActions` is false. Remote callers still pass the dashboard authorization gate.
- The CLI `saga mark-terminal` executes the machine's first declared terminate action and fails
  when the machine declares none.

## Filters and privacy

- `TenantId` and `MessageType` are applied in SQL for the EF admin stores. Saga rows carry
  `TenantId` in their key; an ambient tenant always wins over an explicit filter, so an admin
  request cannot cross tenants. Apply `Schema/0001.upgrade.tenant-key.sql` to a pre-CQRS-154 database.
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
    options.AuthorizationPolicy = "operations";   // required for remote access
    options.RequiredRoles = ["cqrs-admin"];       // optional second gate
    options.EnableDeadLetterReplay = true;
    options.RequireAntiforgeryToken = true;       // cookie-authenticated deployments
});

builder.Services.AddAuthentication("Cookies").AddCookie();
builder.Services.AddAuthorization(options =>
    options.AddPolicy("operations", policy => policy.RequireAuthenticatedUser()));

app.UseAuthentication();
app.UseAuthorization();
app.MapCqrsAdminDashboard();
```

`AllowRemote` alone is not enough: mapping throws unless `AuthorizationPolicy` or `RequiredRoles` is
set. The policy and roles are applied to the whole HTML/JSON group, so an unauthenticated remote
request is rejected by authorization middleware before any admin store is touched. The endpoint
filter also rejects anonymous requests and missing roles as a defense-in-depth check. Register the
named policy in the application; the dashboard does not ship an identity provider.

For reverse proxies, configure ASP.NET Core `ForwardedHeaders` with the exact known proxies and
only then let it rewrite `RemoteIpAddress`. The loopback check trusts the connection address, not
an arbitrary `X-Forwarded-For` header. Keep `AllowRemote` off unless the proxy authenticates and
authorizes callers.

`RequireAntiforgeryToken` protects the replay POST when cookie authentication is used; call
`AddAntiforgery()` and send the request token. Bearer-token APIs do not need CSRF protection. The
default remains off for loopback development.

Open `/_cqrs/admin` for the HTML page. It lists the outbox, dead letters, deferred messages,
inbox rows, schedules, jobs, and sagas, and polls the JSON API every five seconds. A store-status
table reports which admin stores are registered and how many filtered rows each returned. The
page has no external assets and sets a restrictive content security policy.

Filters map to the admin contract: `tenant`, `type`, `status`, `correlation`, `newer-than`,
`older-than`, `limit`, and `offset`. Add `stuck=true` to the snapshot to keep only active sagas
older than `SagaStuckAfter` (ten minutes by default). Malformed dates and numbers return 400; the
limit is clamped to `MaxLimit`.

Per-store mapping:

- **Inbox** — `tenant` and `status` (`processed`/`pending`) apply; the inbox has no message type,
  correlation id, or payload, so those filters and detail payloads stay empty.
- **Scheduler** — `tenant`, `type`, `status` (`leased`/`due`/`scheduled`), and the date range
  (`next run`) apply.
- **Jobs** — `tenant`, `type`, `status` (`queued`/`running`/`succeeded`/`failed`/`canceled`), and
  the date range (`last updated`) apply.
- **Outbox, dead letters, deferred, sagas** — the existing filters and status semantics are
  unchanged.

Safety defaults:

- The dashboard is loopback-only. `AllowRemote` requires `AuthorizationPolicy` or `RequiredRoles`
  at mapping time; keep it behind a trusted proxy that authenticates callers.
- Remote authorization is evaluated before store access. Use `UseAuthentication` and
  `UseAuthorization`, and register the named policy yourself.
- Detail endpoints return `null` payloads. Set `AllowPayloadInspection` and pass
  `includePayload=true` to inspect one; sensitive headers stay redacted as `***`.
- Dead-letter replay is disabled. Set `EnableDeadLetterReplay` only after confirming the handler
  is idempotent; replay remains at-least-once.
- Unregistered stores list as empty, the snapshot's `stores` table reports `registered: false`,
  and their detail endpoints return 501. Missing stores never fail the snapshot.
- The inbox, scheduler, and jobs views are read-only. Saga recovery is exposed only as
  machine-declared retry/terminate/compensate actions, and only when `EnableSagaActions` is true.
- Purge, cancel, and reschedule remain CLI operations. Dead-letter replay and declared saga actions
  are the only HTTP mutations; both are opt-in and audited.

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

## Read-only MCP server

`Jeninnet.CQRS.Mcp` is an optional local Model Context Protocol server. It exposes the handler and
route catalog, schema metadata, and capped outbox/dead-letter/saga health without payloads, headers,
tenant ids, connection strings, or error messages. Register it with
`AddCqrsMcpServer().WithStdioServerTransport()` and keep it local:

- Prefer **stdio** for operator and coding-agent access.
- Do not expose it remotely without authentication, authorization, and a network boundary.
- A missing diagnostics service or admin store fails closed with `available: false`.
- There are no replay, purge, terminate, compensate, reschedule, or cancel tools.

See the [package page](../packages/jeninnet-cqrs-mcp.md) for the tool list, options, and setup.

## Limits

- Support is community-only through GitHub issues and feature requests under MIT. There is no paid
  support, SLA, or guaranteed response time; teams that need an SLA should contract a third-party
  provider. See [ADR-0016](../adr/ADR-0016-community-support-boundary.md).
- A replay can duplicate side effects; handlers must be idempotent.
- EF admin stores write an `AdminAuditRecord` with actor, store, operation, target key, timestamp,
  filter, counts, and result. The record has no payload or headers; redaction applies to detail
  responses. The default in-memory sink is process-local; replace `IAdminAuditSink` with a durable
  sink for compliance.
- The dashboard does not ship an identity provider. It composes with ASP.NET Core authorization
  through `AuthorizationPolicy`/`RequiredRoles` or an explicit `RequireAuthorization` convention.
- The dashboard is not a replacement for Grafana, OpenTelemetry, or a production alerting system.
- The store-status table is a filtered backlog summary, not a readiness signal. Use
  `Jeninnet.CQRS.HealthChecks` (outbox, dead-letter, scheduler, saga, and job backlog checks) and the
  [runbook](runbooks.md) for alerting.
- Scheduler admin reads use the indexed `NextRunTicks` column; inbox and job date filters are
  applied in memory after the tenant/type/status candidates load, matching the existing EF admin
  store behavior on SQLite.
- In-memory inbox, scheduler, and jobs stores implement the read-only admin contracts by default;
  the EF admin stores replace them when `AddCqrsEfAdministration()` or the individual EF
  registrations are used.
- If you replace an in-memory store with a custom implementation, register the matching
  `I*AdminStore` projection as well; the EF registration helpers do this automatically.
- The dashboard and timeline JSON use runtime serialization and are not part of the NativeAOT
  certification.
- Timeline history is bounded in memory (500 entries per saga by default) unless the EF timeline
  store is registered. The EF store trims the same bound per saga and cascades timeline rows when
  a saga is removed or archived.
- A stuck threshold is a triage hint, not proof of failure; inspect the timeline and the dead
  letters before marking a saga terminal.
