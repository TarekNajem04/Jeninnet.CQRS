# Jeninnet.CQRS.Transport.PostgreSql

PostgreSQL queue transport for the Jeninnet CQRS pipeline.

## When to use

- Use this package when messages must cross a process boundary and PostgreSQL is already the
  operational database.
- Do not use it as a high-throughput broker replacement; polling and row locks have different
  capacity characteristics. Do not put domain logic in the transport handler.

## Install

```powershell
dotnet add package Jeninnet.CQRS.Transport.PostgreSql --version 1.0.0-preview.2
```

## Target frameworks

`net10.0;net11.0`

## Dependencies

Package references:

- `Npgsql`

## Package guide

PostgreSQL queue transport for `Jeninnet.CQRS`: durable row leasing with `FOR UPDATE SKIP LOCKED`,
visibility timeout, retry, poison/dead-letter handling, and the same envelope/handler contract as
the broker transports.

```csharp
builder.Services.AddCqrsMessageSerialization();
builder.Services.AddSingleton<IMessageTransportHandler, OrderMessageHandler>();
builder.Services.AddCqrsPostgreSql(options => {
    options.ConnectionString = connectionString;
    options.QueuePrefix = "orders";
});
```

`AddCqrsPostgreSql` selects `CqrsTransportMode.External`, registers the transport, and adds a hosted
service that owns its lifetime. The application owns the queue table; `EnsureSchema` defaults to
`false` so production startup never migrates silently.

### Schema

Run this once per database (or set `EnsureSchema = true` for local development/tests):

```sql
CREATE TABLE IF NOT EXISTS "public"."cqrs_transport_messages" (
    sequence BIGINT GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
    queue_name VARCHAR(256) NOT NULL,
    message_id VARCHAR(256) NOT NULL,
    message_type VARCHAR(1024) NOT NULL,
    content_type VARCHAR(256) NOT NULL,
    payload BYTEA NOT NULL,
    correlation_id VARCHAR(256) NULL,
    causation_id VARCHAR(256) NULL,
    tenant_id VARCHAR(256) NULL,
    partition_key VARCHAR(256) NULL,
    headers_json TEXT NOT NULL,
    message_version INTEGER NOT NULL,
    enqueued_at_utc BIGINT NOT NULL,
    available_at_utc BIGINT NOT NULL,
    locked_until_utc BIGINT NULL,
    lock_token VARCHAR(64) NULL,
    delivery_count INTEGER NOT NULL DEFAULT 0,
    delivery_mode INTEGER NOT NULL
);

CREATE INDEX IF NOT EXISTS "ix_cqrs_transport_messages_queue"
    ON "public"."cqrs_transport_messages"
    (queue_name, available_at_utc, locked_until_utc, sequence);
```

When `EnsureSchema` is enabled, concurrent application instances serialize creation with a
transaction-scoped PostgreSQL advisory lock, so a rolling deploy does not race the table/index.

### Delivery model

- Each registered `IMessageTransportHandler` owns one queue name (`{QueuePrefix}.{index}`).
- `SendAsync` inserts one row for the first handler; `PublishAsync` inserts one row per handler.
- The lease statement selects identity-ordered rows with `FOR UPDATE SKIP LOCKED`, so workers claim
  different rows without blocking each other.
- A successful handler deletes the row. A failed handler increments `delivery_count` and becomes
  available again after `RetryDelay`; at `MaxDeliveryCount`, the envelope is recorded in
  `IDeadLetterStore`.
- Delivery is at-least-once, never exactly-once. Keep handlers idempotent.

### Options

| Option | Default | Purpose |
|---|---|---|
| `ConnectionString` | required | PostgreSQL connection |
| `SchemaName` / `TableName` | `public` / `cqrs_transport_messages` | Queue table |
| `QueuePrefix` | naming convention prefix | Stable queue-name prefix |
| `EnsureSchema` | `false` | Create table/index on startup |
| `PollInterval` | 250 ms | Idle poll interval |
| `VisibilityTimeout` | 1 minute | Row lease duration |
| `RetryDelay` | 5 s | Retry delay after failure |
| `MaxDeliveryCount` | 5 | Poison threshold |
| `BatchSize` | 1 | Rows leased per poll |
| `CommandTimeoutSeconds` | 30 | SQL command timeout |

### Capacity and operations

Polling and row locks fit low-to-moderate throughput and teams that already operate PostgreSQL.
They are not a broker: high fan-out, very high rates, or many idle consumers increase contention
and polling load. Inspect backlog with
`SELECT queue_name, COUNT(*) FROM public.cqrs_transport_messages GROUP BY queue_name` and the
`available_at_utc`/`locked_until_utc` columns. Tune `BatchSize`, `PollInterval`, autovacuum, and the
queue index together.

### AOT and trimming

Npgsql is a provider dependency outside the NativeAOT claim. Verify the selected Npgsql version
before publishing natively. See the [AOT transport matrix](../guides/aot.md).

## Related packages

- [Jeninnet.CQRS](../packages/jeninnet-cqrs.md)
- [Jeninnet.CQRS.Transport.SqlServer](../packages/jeninnet-cqrs-transport-sqlserver.md)

## Links

- [Package index](../packages.md)
- [NuGet package](https://www.nuget.org/packages/Jeninnet.CQRS.Transport.PostgreSql/)
- [Transport guide](../guides/transports.md)
- [Source](https://github.com/TarekNajem04/Jeninnet.CQRS/tree/main/src/Jeninnet.CQRS.Transport.PostgreSql)
- [Package README](https://github.com/TarekNajem04/Jeninnet.CQRS/blob/main/src/Jeninnet.CQRS.Transport.PostgreSql/README.md)
- [API reference](xref:Jeninnet.CQRS)
- [Release notes](../releases/v1.0.0-preview.2.md)
