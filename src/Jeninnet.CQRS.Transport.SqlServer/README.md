# Jeninnet.CQRS.Transport.SqlServer

SQL Server queue transport for `Jeninnet.CQRS`: durable row leasing, visibility timeout, retry,
poison/dead-letter handling, and the same envelope/handler contract as the broker transports.

```csharp
builder.Services.AddCqrsMessageSerialization();
builder.Services.AddSingleton<IMessageTransportHandler, OrderMessageHandler>();
builder.Services.AddCqrsSqlServer(options => {
    options.ConnectionString = connectionString;
    options.QueuePrefix = "orders";
});
```

`AddCqrsSqlServer` selects `CqrsTransportMode.External`, registers the transport, and adds a hosted
service that owns its lifetime. The application owns the queue table; `EnsureSchema` defaults to
`false` so production startup never migrates silently.

## Schema

Run this once per database (or set `EnsureSchema = true` for local development/tests):

```sql
IF OBJECT_ID(N'[dbo].[CqrsTransportMessages]', N'U') IS NULL
BEGIN
    CREATE TABLE [dbo].[CqrsTransportMessages] (
        sequence BIGINT IDENTITY(1,1) NOT NULL PRIMARY KEY,
        queue_name NVARCHAR(256) NOT NULL,
        message_id NVARCHAR(256) NOT NULL,
        message_type NVARCHAR(1024) NOT NULL,
        content_type NVARCHAR(256) NOT NULL,
        payload VARBINARY(MAX) NOT NULL,
        correlation_id NVARCHAR(256) NULL,
        causation_id NVARCHAR(256) NULL,
        tenant_id NVARCHAR(256) NULL,
        partition_key NVARCHAR(256) NULL,
        headers_json NVARCHAR(MAX) NOT NULL,
        message_version INT NOT NULL,
        enqueued_at_utc BIGINT NOT NULL,
        available_at_utc BIGINT NOT NULL,
        locked_until_utc BIGINT NULL,
        lock_token NVARCHAR(64) NULL,
        delivery_count INT NOT NULL DEFAULT(0),
        delivery_mode INT NOT NULL
    );
END;

IF NOT EXISTS (
    SELECT 1 FROM sys.indexes
    WHERE name = N'IX_CqrsTransportMessages_queue'
      AND object_id = OBJECT_ID(N'[dbo].[CqrsTransportMessages]'))
BEGIN
    CREATE INDEX [IX_CqrsTransportMessages_queue]
        ON [dbo].[CqrsTransportMessages]
        (queue_name, available_at_utc, locked_until_utc, sequence);
END;
```

When `EnsureSchema` is enabled, concurrent application instances serialize creation with
`sp_getapplock` on the transaction, so a rolling deploy does not race the table/index.

## Delivery model

- Each registered `IMessageTransportHandler` owns one queue name (`{QueuePrefix}.{index}`).
- `SendAsync` inserts one row for the first handler; `PublishAsync` inserts one row per handler.
- `LeaseAsync` uses `READPAST`/`UPDLOCK` and an identity-ordered `TOP` claim, so one row is owned by
  one worker until the visibility timeout expires.
- A successful handler deletes the row. A failed handler increments `delivery_count` and becomes
  available again after `RetryDelay`. At `MaxDeliveryCount`, the envelope is recorded in
  `IDeadLetterStore` and the row is removed.
- Delivery is **at-least-once**, never exactly-once. Keep handlers idempotent.
- Ordering is the identity sequence per queue; it is not a global order across queues.

## Options

| Option | Default | Purpose |
|---|---|---|
| `ConnectionString` | required | SQL Server connection |
| `SchemaName` / `TableName` | `dbo` / `CqrsTransportMessages` | Queue table |
| `QueuePrefix` | naming convention prefix | Stable queue-name prefix; set per application |
| `EnsureSchema` | `false` | Create table/index on startup |
| `PollInterval` | 250 ms | Idle poll interval |
| `VisibilityTimeout` | 1 minute | Row lease duration |
| `RetryDelay` | 5 s | Delay before a failed row is eligible again |
| `MaxDeliveryCount` | 5 | Poison threshold |
| `BatchSize` | 1 | Maximum rows leased per poll |
| `CommandTimeoutSeconds` | 30 | SQL command timeout |

## Capacity and operations

Polling and row locks make this a good fit for low-to-moderate throughput and teams that already
operate SQL Server. It is not a broker: high fan-out, very high message rates, or many idle
consumers increase contention and polling load. Use a queue depth query such as
`SELECT queue_name, COUNT(*) FROM dbo.CqrsTransportMessages GROUP BY queue_name` and the
`available_at_utc`/`locked_until_utc` columns to inspect backlog and leases. Tune `BatchSize`,
`PollInterval`, and the table/index maintenance together, and keep a separate database or schema
from the EF outbox unless the transaction boundary is reviewed.

## Tests and frameworks

Targets `netstandard2.0`, `net10.0`, and `net11.0`. The integration suite uses
`CQRS_SQLSERVER_CONNECTION`; it covers the shared transport contract, poison/dead-letter handling,
and restart/lease redelivery. Tests are inconclusive when the variable is absent.

## AOT and trimming

The SQL Server client is a provider SDK and is outside the NativeAOT claim. The transport and
serializer path remain trim-clean where the provider supports trimming; verify the selected
`Microsoft.Data.SqlClient` version before publishing natively.
