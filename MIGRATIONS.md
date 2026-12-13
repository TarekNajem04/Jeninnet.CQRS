# Migrations and compatibility

This file is the public record of compatibility policy and of every intentional public API change
that adopters may need to migrate.

## Current policy: pre-1.0 development and maintenance

Until the first official stable **`1.0.0.0`** release:

- Every release is a **development and maintenance release**. There is no scope freeze and no
  distinction between "maintenance-only" and "feature" previews.
- New features, packages, and target-framework support may be added at any time.
- Public APIs may be **added, renamed, changed, split, or removed** without compatibility shims.
- Source compatibility and binary compatibility between preview packages are **not guaranteed**.
- Public APIs that exist only to preserve compatibility with an older preview are removed instead
  of being carried forward.
- Every intentional rename, removal, or behavior break is recorded in the migration log below with
  the old shape, the new shape, and the required adopter action.

`1.0.0.0` is the compatibility boundary. Changes made **after** that stable release follow SemVer:
breaking public changes require a major version, and deprecations receive a migration path.

> Package SemVer is expressed as `1.0.0`; `1.0.0.0` refers to the stable assembly/file version of
> that first official release.

## Current development line

The current line is `1.0.0-preview.2` plus post-preview development. It contains additive work and
one compatibility-only removal:

- Added gRPC, NATS JetStream, Redis Streams, and Google Cloud Pub/Sub transports.
- Added the read-only operations dashboard/API, saga timeline and stuck-saga triage, deterministic
  schema registry, and distributed scheduler leadership.
- Certificated AOT/trimming and legacy `netstandard2.0`/`net462` consumers.
- Added source-generated endpoint metadata (`CqrsEndpointAttribute` + generator).
- Removed the unused `EfDeferredStoreOptions` compatibility surface.

## Migration log

| Date | Version | Change | Migration |
|---|---|---|---|
| 2026-12-06 | post-`1.0.0-preview.2` | Added `Jeninnet.CQRS.Transport.Grpc`. | Add the new package when gRPC messaging is required; no change to existing transports. |
| 2026-12-06 | post-`1.0.0-preview.2` | Added `Jeninnet.CQRS.Transport.Nats`. | Add the new package when NATS JetStream is required; no change to existing transports. |
| 2026-12-06 | post-`1.0.0-preview.2` | Added `Jeninnet.CQRS.Transport.Redis`. | Add the new package when Redis Streams is required; no change to existing transports. |
| 2026-12-06 | post-`1.0.0-preview.2` | Added `Jeninnet.CQRS.Transport.GooglePubSub`. | Add the new package when Google Cloud Pub/Sub is required; no change to existing transports. |
| 2026-12-06 | post-`1.0.0-preview.2` | Added `CqrsEndpointAttribute` and the source-generated endpoint mapper. | Add the attribute to an empty `static partial` endpoint class and reference `Jeninnet.CQRS.Generators` as an analyzer. |
| 2026-12-06 | post-`1.0.0-preview.2` | Removed `EfDeferredStoreOptions` and the unused `configureStore` parameter from `AddCqrsEfDeferredDelivery`. The option's `MaxAttempts` value was never read. | Remove the second delegate and the `EfDeferredStoreOptions` configuration. If constructing `EfDeferredStore` directly, remove the `IOptions<EfDeferredStoreOptions>` argument. |
| 2026-12-06 | post-`1.0.0-preview.2` | Added W3C trace-context propagation across transports, the receive pipeline, outbox, deferred delivery, dead letters, recurring dispatch, and the scheduler. EF message tables gained a nullable `TraceContext` column. | New databases created with `EnsureCreated` need no action. For an existing schema, add `TraceContext NVARCHAR(MAX) NULL` to `DeferredCommands`, `DeadLetters`, `OutboxNotifications`, and `ScheduledMessages`; legacy rows read as no trace. The new `TransportMessageOptions.TraceContext`, `ITraceContextCarrier`, `ITransportTracing`, and `TransportTraceContext` members are additive. |
| 2026-12-06 | post-`1.0.0-preview.2` | Added the transactional command outbox (`ICommandOutbox`, `OutboxCommand<T>`, `OutboxCommandOptions`, `IOutboxDelivery`). `OutboxNotifications` gained nullable `DeliveryMode` and `MessageVersion` columns. | New databases created with `EnsureCreated` need no action. For an existing schema, add `DeliveryMode INT NULL` and `MessageVersion INT NULL` to `OutboxNotifications`; legacy rows keep notification publish semantics and read as version 1. `AddCqrsNotificationOutbox()`/`AddCqrsOutboxRelay<T>()` now also register `ICommandOutbox`; no extra registration call is required. |
| 2026-12-07 | post-`1.0.0-preview.2` | Hardened the admin dashboard: `AllowRemote=true` now requires `CqrsAdminOptions.AuthorizationPolicy` or `RequiredRoles`; added antiforgery opt-in and `AdminAuditRecord.Target`. | Configure a named authorization policy or roles for remote access, add `UseAuthentication`/`UseAuthorization`, and register the policy. Set `RequireAntiforgeryToken` for cookie authentication. Audit targets are additive; existing sinks keep working. |
| 2026-12-07 | post-`1.0.0-preview.2` | Added optional payload encryption (`Jeninnet.CQRS.Encryption`). Enabling it replaces the default `IMessageSerializer` and changes the durable/claim-check payload format to an AES-GCM envelope. | Drain or migrate existing plaintext rows before enabling encryption; old plaintext rows are not readable by the encrypted serializer. Keep old keys in `IEncryptionKeyProvider` until rotated rows are drained, and back up keys before enabling. This is payload protection, not a replacement for TLS or a secret manager. |
| 2026-12-08 | post-`1.0.0-preview.2` | SignalR and gRPC server mappings now require authorization by default. `MapCqrsSignalRHub` and `MapCqrsGrpc` call `RequireAuthorization()`, and the SignalR hub also carries `[Authorize]`. | Configure the host's authentication and authorization policy, or pass `allowAnonymous: true` only for a local, trusted relay. Every connected client receives every published envelope, so separate hosts remain the tenant-isolation boundary. |
| 2026-12-08 | post-`1.0.0-preview.2` | Core dispatchers/broker are scoped; the in-process outbox dispatcher uses leases, backoff, and dead-lettering; EF outbox ghost rows move to dead letters; a post-commit participant failure no longer fails the request. | No source change for normal DI/handler code. If you constructed `OutboxDispatcher` or `TransactionBehavior` manually, the new constructor parameters are optional. Monitor the Critical `TransactionParticipantCommitFailed` log: a post-commit participant failure means the business write is durable but its staged effects may be missing. |
| 2026-12-08 | post-`1.0.0-preview.2` | Saga transitions now persist outgoing commands, notifications, and schedules in `SagaEffects` in the same transaction as the state. The hosted effect pump retries them with backoff; follow-up failures no longer fail the event publisher. | New databases created with `EnsureCreated` need no action. For an existing database, add the `SagaEffects` table using the SQL in the `Jeninnet.CQRS.Sagas.EntityFrameworkCore` README. A custom `ISagaStore` keeps the historical immediate-dispatch behavior unless it also implements `ISagaEffectStore`. Tune `SagaOptions` effect settings as needed. |
| 2026-12-08 | post-`1.0.0-preview.2` | Saga identity now includes `TenantId`: the saga, archive, timeline, effect, and admin queries are tenant-scoped, so tenants can share a correlation id. | New databases created with `EnsureCreated` need no action. For SQL Server/Azure SQL, run `Schema/0001.upgrade.tenant-key.sql`; existing rows receive the empty tenant. SQLite must recreate or rebuild the tables. Set `ITenantContext.BeginScope` before dispatching when tenancy is enabled. |
| 2026-12-08 | post-`1.0.0-preview.2` | File-system claim-check keys must be 64 lowercase hex characters; Azure Storage Queues records undecodable poison bodies as unresolved dead letters; Redis consumer groups start at `StreamBeginning`. | No key migration is required for keys written by the shipped content-addressed store (they are already SHA-256 hex). Custom stores that use arbitrary keys must keep them inside the root directory or switch to the shipped key policy. |
| 2026-12-11 | post-`1.0.0-preview.2` | `Jeninnet.CQRS.Transport.Mqtt` moved to MQTTnet 5.2.0.1603 and dropped the `netstandard2.0`/`net462` asset. The package now targets `net10.0;net11.0`. | **Breaking TFM change:** adopters using the MQTT transport on legacy frameworks must pin the frozen `1.0.0-preview.2` package (MQTTnet 4.3.7, last published with that asset) or implement a custom `IMessageTransport`. The CQRS core keeps its `netstandard2.0`/`net462` assets. See ADR-0011. |


### W3C trace-context persistence

The core envelope writes `traceparent`, `tracestate`, and `baggage` from the current activity. The
EF stores persist the encoded context in a nullable column so an outbox relay, deferred pump,
dead-letter replay, or scheduler fire keeps the producer trace. New databases get the column from
`EnsureCreated`; existing databases need:

```sql
ALTER TABLE DeferredCommands ADD TraceContext NVARCHAR(MAX) NULL;
ALTER TABLE DeadLetters ADD TraceContext NVARCHAR(MAX) NULL;
ALTER TABLE OutboxNotifications ADD TraceContext NVARCHAR(MAX) NULL;
ALTER TABLE ScheduledMessages ADD TraceContext NVARCHAR(MAX) NULL;
```

Rows written before the change have `NULL` and start a new trace on delivery. No application code
change is required; only hosts that implement `IDeferredEnvelope` directly may optionally implement
`ITraceContextCarrier` to participate.

### `EfDeferredStoreOptions` removal

Before:

```csharp
builder.Services.AddCqrsEfDeferredDelivery(
    db => db.UseSqlite("Data Source=app.db"),
    store => store.MaxAttempts = 10);
```

After:

```csharp
builder.Services.AddCqrsEfDeferredDelivery(
    db => db.UseSqlite("Data Source=app.db"));
```

Direct construction before:

```csharp
var store = new EfDeferredStore(
    factory,
    Options.Create(new EfDeferredStoreOptions()),
    serializer,
    claimChecks,
    upgrades);
```

Direct construction after:

```csharp
var store = new EfDeferredStore(
    factory,
    serializer,
    claimChecks,
    upgrades);
```

The removed options type and parameter had no runtime effect. No other public API removal is
recorded for this development line.

| 2026-12-08 | post-`1.0.0-preview.2` | The HTTP transport HMAC now signs canonical metadata (message id, type, tenant, timestamp) plus a SHA-256 hash of the body, and receivers enforce a clock-skew window. | **Breaking for custom receivers:** replace body-only verification with `HttpTransportWire.VerifySignature(headers, payload, secret)`, which rejects replayed or metadata-altered messages outside `DefaultMaxClockSkew` (five minutes). Senders using `HmacSecret` need no change; update the receiver at the same time as the package. |

| 2026-12-08 | post-`1.0.0-preview.2` | The AWS transport now refuses to start when oversize payloads would be staged in the in-memory claim-check store. | **Action required:** register a durable `IClaimCheckStore` (`AddCqrsFileSystemClaimCheck`, S3, Azure Blob, or EF Core) before `AddCqrsAws`. Local tests may set `AwsTransportOptions.AllowInMemoryClaimCheck = true`; production must not. |

| 2026-12-08 | post-`1.0.0-preview.2` | Kafka consumer groups are now always `{ConsumerGroup}.{handlerIndex}` and poison records are dead-lettered to `{topic}.dlq` after `MaxHandlerAttempts`. | **Action required:** a single-handler deployment that used the bare `{ConsumerGroup}` starts a new group and replays the topic from the earliest offset. Set `ConsumerGroup` so the new id matches the old one if replay is unacceptable, or accept the replay. Consume `{topic}.dlq` for poison records. |
| 2026-12-08 | post-`1.0.0-preview.2` | Azure Service Bus abandons a failed delivery until `MaxDeliveryCount` before recording and dead-lettering it, instead of dead-lettering the first failure. | No code change; tune `MaxDeliveryCount` (default 10) if the entity cap differs. Expect up to that many redeliveries for a persistent failure. |

| 2026-12-08 | post-`1.0.0-preview.2` | SQL queue completion and NATS ack failures are no longer treated as handler failures. | No API change. A failed completion/ack now redelivers an already-handled message (at-least-once) instead of retrying the handler or counting toward the dead-letter cap. Consumers must stay idempotent, as before. |

| 2026-12-08 | post-`1.0.0-preview.2` | All claim-check stores now use the same content-addressed key (64 lowercase hex SHA-256 over content type + payload); the in-memory and EF stores previously used random GUID keys. Outbox delete-mode retention is reference-aware. | No data migration: rows keep their stored key and reads resolve unchanged. New puts of identical content return the same key and share one blob/row. Custom code must not assume keys are random or unique per put. A claim-check blob is deleted only when no outbox, archive, deferred, dead-letter, or idempotency row still references it. |

| 2026-12-08 | post-`1.0.0-preview.2` | Removed the unused `EndpointConfiguration.PrefetchCount`, `ConcurrentLimit`, and `DeadLetterTarget` members and their builder methods (`WithPrefetch`, `WithConcurrency`, `WithDeadLetterTarget`). | **Action required:** delete those calls. Prefetch, concurrency, and dead-letter routing are configured on the transport options that own them (`RabbitMqTransportOptions.PrefetchCount`, `AzureServiceBusTransportOptions.PrefetchCount`, `NatsTransportOptions.PrefetchCount`, broker DLQ settings), not on the shared endpoint policy. |
| 2026-12-08 | post-`1.0.0-preview.2` | Removed `CqrsTransportOptions` and `CqrsTransportMode`; registration no longer records a transport mode. | **Action required:** delete reads of `IOptions<CqrsTransportOptions>` and `Mode` assertions. `AddCqrsInMemoryTransport()` still replaces the transport; the registered `IMessageTransport` is the source of truth. |

| 2026-12-08 | post-`1.0.0-preview.2` | SignalR `Publish` now targets tenant/type subscription groups instead of every connected client; clients must declare `SignalRTransportOptions.Subscriptions` and the hub must expose `SubscribeAsync`. | **Breaking for mixed versions:** upgrade the relay hub and every client together. A client with no subscriptions receives no published messages. Override `CqrsTransportHub.CanSubscribe` to bind a requested tenant to the caller's claim. The gRPC relay already routes by message type and subject; use the subject as the tenant partition and enforce it in the host's authorization policy. |

| 2026-12-08 | post-`1.0.0-preview.2` | Added `ITransportFaultInjector` (a test/diagnostic seam) and an optional `faults` constructor parameter on the SQL Server and PostgreSQL transports. | Additive; production hosts pass nothing. The shared contract suite uses the seam to prove completion failure redelivers an already-handled message and a long handler is not duplicated while the SQL lease renewal runs. |

## Durable EF schema versioning (CQRS-155)

- Durable EF packages (`Jeninnet.CQRS.Idempotency.EntityFrameworkCore`, `Jeninnet.CQRS.Sagas.EntityFrameworkCore`) store schema version rows in `__CqrsSchemaVersions` (component + version).
- `EnsureCreated` is for tests/samples only. Production hosts should run `IdempotencySchemaManager.MigrateAsync()` / `SagaSchemaManager.MigrateAsync()` during deployment, or explicitly opt into startup migration.
- `AddCqrsEfDurabilitySchema(...)` / `AddCqrsEfSagaSchema(...)` enable opt-in startup validation (`ValidateSchemaOnStartup`) and optional startup migration (`AutoMigrateOnStartup`).
- SQL Server/Azure SQL scripts live under each package `Schema/` folder (`0001.baseline.sql` plus versioned `*.upgrade.*.sql` scripts). Pre-versioned SQL Server/Azure SQL databases can be upgraded in place via `MigrateAsync()` (applies idempotent upgrade scripts and stamps the version) or by applying the package scripts manually before validation.
- SQLite/local dev may use `EnsureCreated` for fresh test/sample databases and then stamp/migrate through the schema manager; SQLite cannot perform in-place primary-key rebuilds required by some historical saga upgrades.
- Versioned migration supports SQL Server/Azure SQL and SQLite. Other relational providers must apply the SQL Server scripts manually or use `EnsureCreated` for development; `MigrateAsync()` throws `NotSupportedException` for them instead of guessing.

## Compatibility suppressions

`src/Jeninnet.CQRS/CompatibilitySuppressions.xml` remains because it suppresses **target-framework
asset-shape** differences for source-linked `TimeProvider`/`ITimer` polyfills. It is not a
compatibility promise between releases and does not preserve removed preview APIs.

## Recording a future change

Add a row to the migration log whenever a public API is renamed, removed, or changes behavior.
Include the date, version, old shape, new shape, and the exact adopter action. Before `1.0.0.0`,
the required action may be "delete the old call"; after `1.0.0.0`, provide a deprecation path and
follow SemVer.
