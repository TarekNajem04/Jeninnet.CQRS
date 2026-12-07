# Jeninnet.CQRS.Transport.SqlServer

SQL Server queue transport for the Jeninnet CQRS pipeline.

## When to use

- Use this package when messages must cross a process boundary and SQL Server is already the
  operational database.
- Do not use it as a high-throughput broker replacement; polling and row locks have different
  capacity characteristics. Do not put domain logic in the transport handler.

## Install

```powershell
dotnet add package Jeninnet.CQRS.Transport.SqlServer --version 1.0.0-preview.2
```

## Target frameworks

`netstandard2.0;net10.0;net11.0`

## Dependencies

Package references:

- `Microsoft.Data.SqlClient`

## Package guide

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

### Schema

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

### Delivery model

- Each registered `IMessageTransportHandler` owns one queue name (`{QueuePrefix}.{index}`).
- `SendAsync` inserts one row for the first handler; `PublishAsync` inserts one row per handler.
- `LeaseAsync` uses `READPAST`/`UPDLOCK` and an identity-ordered `TOP` claim. A successful handler
  deletes the row. A failed handler increments `delivery_count` and becomes available again after
  `RetryDelay`; at `MaxDeliveryCount`, the envelope is recorded in `IDeadLetterStore`.
- Delivery is at-least-once, never exactly-once. Keep handlers idempotent.

### Options

| Option | Default | Purpose |
|---|---|---|
| `ConnectionString` | required | SQL Server connection |
| `SchemaName` / `TableName` | `dbo` / `CqrsTransportMessages` | Queue table |
| `QueuePrefix` | naming convention prefix | Stable queue-name prefix |
| `EnsureSchema` | `false` | Create table/index on startup |
| `PollInterval` | 250 ms | Idle poll interval |
| `VisibilityTimeout` | 1 minute | Row lease duration |
| `RetryDelay` | 5 s | Retry delay after failure |
| `MaxDeliveryCount` | 5 | Poison threshold |
| `BatchSize` | 1 | Rows leased per poll |
| `CommandTimeoutSeconds` | 30 | SQL command timeout |

### Capacity and operations

Polling and row locks fit low-to-moderate throughput and teams that already operate SQL Server.
They are not a broker: high fan-out, very high rates, or many idle consumers increase contention
and polling load. Inspect backlog with
`SELECT queue_name, COUNT(*) FROM dbo.CqrsTransportMessages GROUP BY queue_name` and the
`available_at_utc`/`locked_until_utc` columns. Tune `BatchSize`, `PollInterval`, and index
maintenance together.

### AOT and trimming

`Microsoft.Data.SqlClient` is a provider SDK outside the NativeAOT claim. Verify the selected
client version before publishing natively. See the [AOT transport matrix](../guides/aot.md).

## Related packages

- [Jeninnet.CQRS](../packages/jeninnet-cqrs.md)
- [Jeninnet.CQRS.Transport.PostgreSql](../packages/jeninnet-cqrs-transport-postgresql.md)

## Links

- [Package index](../packages.md)
- [NuGet package](https://www.nuget.org/packages/Jeninnet.CQRS.Transport.SqlServer/)
- [Transport guide](../guides/transports.md)
- [Source](https://github.com/TarekNajem04/Jeninnet.CQRS/tree/main/src/Jeninnet.CQRS.Transport.SqlServer)
- [Package README](https://github.com/TarekNajem04/Jeninnet.CQRS/blob/main/src/Jeninnet.CQRS.Transport.SqlServer/README.md)
- [API reference](xref:Jeninnet.CQRS)
- [Release notes](../releases/v1.0.0-preview.2.md)
