# Jeninnet.CQRS.Sagas.EntityFrameworkCore

Entity Framework Core persistence for Jeninnet CQRS sagas.

## When to use

- Use this package when durable CQRS state must be stored with Entity Framework Core.
- Do not use it when an in-memory store is sufficient for tests/dev, or when your persistence model is not EF Core.

## Install

```powershell
dotnet add package Jeninnet.CQRS.Sagas.EntityFrameworkCore --version 1.0.0-preview.3
```

## Target frameworks

`net10.0;net11.0`

## Dependencies

Package references:

- `Microsoft.EntityFrameworkCore`

## Package guide

﻿# Jeninnet.CQRS.Sagas.EntityFrameworkCore

Durable `ISagaStore` for `Jeninnet.CQRS.Sagas` on Entity Framework Core. One row stores a saga id,
the state type, the serialized state, and a version token; concurrent writers are resolved by the
version token and surface `SagaConcurrencyException`.

```csharp
builder.Services.AddCqrs();
builder.Services.AddCqrsEfSagas<OrderSaga>(
    db => db.UseSqlite("Data Source=sagas.db"));
builder.Services.AddCqrsEfSagaSchema(options => options.ValidateSchemaOnStartup = true);
```

`AddCqrsEfSagas<T>()` calls `AddCqrsSagas<T>()` and replaces the in-memory store with
`EfSagaStore` (last registration wins). Without `configureDb`, register
`IDbContextFactory<SagaDbContext>` yourself first. The package targets `net10.0;net11.0`; EF Core
ships no `netstandard2.0` leg.

## Schema and migrations

`EnsureCreated` is for tests/samples only. Production hosts should apply versioned SQL scripts from
`Schema/` (shipped in the package) or call `SagaSchemaManager.MigrateAsync()` during deployment.
`AddCqrsEfSagaSchema(...)` enables opt-in startup validation (`ValidateSchemaOnStartup`) and/or
opt-in startup migration (`AutoMigrateOnStartup`). The schema version is stored in
`__CqrsSchemaVersions`.

`Schema/0001.baseline.sql` is the reviewable SQL Server/Azure SQL equivalent of the EF model.
`EfSagaSchemaScriptTests` compares the two (tables, column types/lengths, and indexes) so the managed script
cannot drift.

## Admin operations

Register the saga admin store to list rows, inspect a serialized state, and mark
a stuck saga terminal:

```csharp
builder.Services.AddCqrsEfSagaAdministration();
```

`ISagaAdminStore` applies state-type and saga-id filters in SQL, reads state
payloads only for `GetAsync`, writes an audit record for terminal marks, and
redacts headers through `AdminHeaderRedaction`. Marking a saga terminal sets
`CurrentState` to `Terminal` and bumps the row version; it never deletes state.
The operations runbook documents the safe replay and purge procedure.

## Timeline table

`AddCqrsEfSagaTimeline()` replaces the in-memory timeline with `EfSagaTimelineStore` and writes the
same observer entries to the `SagaTimeline` table:

```csharp
builder.Services.AddCqrsEfSagas<OrderSaga>(
    db => db.UseSqlite("Data Source=sagas.db"));
builder.Services.AddCqrsEfSagaTimeline();
```

The table is append-only and trimmed to `SagaTimelineOptions.MaxEntriesPerSaga` per saga after each
append (500 by default). `EnsureCreated`/schema creation creates it for tests/samples; production databases need the additive
table and tenant-key upgrade below. The archive table keeps the tenant id with the state columns.

```sql
CREATE TABLE SagaTimeline (
    Id BIGINT IDENTITY(1,1) NOT NULL PRIMARY KEY,
    TenantId NVARCHAR(128) NOT NULL,
    StateType NVARCHAR(1024) NOT NULL,
    SagaId NVARCHAR(256) NOT NULL,
    TimestampUtc DATETIMEOFFSET NOT NULL,
    Kind INT NOT NULL,
    FromState NVARCHAR(128) NULL,
    ToState NVARCHAR(128) NULL,
    MessageType NVARCHAR(1024) NULL,
    Status NVARCHAR(32) NULL,
    Version BIGINT NULL,
    IsTimeout BIT NOT NULL,
    StepId NVARCHAR(512) NULL,
    ErrorType NVARCHAR(1024) NULL,
    ErrorMessage NVARCHAR(2048) NULL,
    CONSTRAINT FK_SagaTimeline_Sagas FOREIGN KEY (TenantId, StateType, SagaId)
        REFERENCES Sagas (TenantId, StateType, SagaId) ON DELETE CASCADE
);
CREATE INDEX IX_SagaTimeline_TenantId_StateType_SagaId
    ON SagaTimeline (TenantId, StateType, SagaId);
```

The foreign key cascades deletes, so removing or archiving a saga removes its timeline rows.

## Schema

Use `SagaSchemaManager.MigrateAsync()` (or the versioned SQL scripts in `Schema/`) for production. `EnsureCreated` is for tests/samples only; for manual SQL Server setup use
equivalent:

```sql
CREATE TABLE Sagas (
    TenantId NVARCHAR(128) NOT NULL,
    StateType NVARCHAR(1024) NOT NULL,
    SagaId NVARCHAR(256) NOT NULL,
    State VARBINARY(MAX) NOT NULL,
    CurrentState NVARCHAR(128) NOT NULL,
    Progress NVARCHAR(MAX) NOT NULL,
    Version BIGINT NOT NULL,
    CreatedAtUtc DATETIMEOFFSET NOT NULL,
    UpdatedAtUtc DATETIMEOFFSET NOT NULL,
    CONSTRAINT PK_Sagas PRIMARY KEY (TenantId, StateType, SagaId)
);
CREATE INDEX IX_Sagas_UpdatedAtUtc ON Sagas (UpdatedAtUtc);

CREATE TABLE SagaEffects (
    TenantId NVARCHAR(128) NOT NULL,
    [Key] NVARCHAR(64) NOT NULL,
    SagaId NVARCHAR(256) NOT NULL,
    StateType NVARCHAR(1024) NOT NULL,
    Kind INT NOT NULL,
    MessageType NVARCHAR(1024) NOT NULL,
    ResultType NVARCHAR(1024) NULL,
    Payload VARBINARY(MAX) NOT NULL,
    DueUtc DATETIME2 NOT NULL,
    NextAttemptUtc DATETIME2 NOT NULL,
    Attempts INT NOT NULL,
    LeaseOwner NVARCHAR(256) NULL,
    LeaseExpiresAtUtc DATETIME2 NULL,
    FailedAtUtc DATETIME2 NULL,
    LastErrorType NVARCHAR(1024) NULL,
    LastErrorMessage NVARCHAR(2048) NULL,
    CreatedAtUtc DATETIME2 NOT NULL,
    Version BIGINT NOT NULL,
    CONSTRAINT PK_SagaEffects PRIMARY KEY (TenantId, [Key]),
    CONSTRAINT FK_SagaEffects_Sagas FOREIGN KEY (TenantId, StateType, SagaId) REFERENCES Sagas(TenantId, StateType, SagaId) ON DELETE CASCADE
);
CREATE INDEX IX_SagaEffects_NextAttemptUtc_LeaseExpiresAtUtc
    ON SagaEffects (NextAttemptUtc, LeaseExpiresAtUtc);
CREATE UNIQUE INDEX IX_SagaEffects_Key ON SagaEffects ([Key]);
CREATE INDEX IX_SagaEffects_SagaId_StateType ON SagaEffects (SagaId, StateType);
```

The composite key lets two machines reuse the same correlation id without sharing state. `State`
is produced by the configured `IMessageSerializer`; the default is UTF-8 JSON. `CurrentState` is
copied out for health queries and `Progress` holds the JSON completed/compensated step ids.
`Version` is the optimistic-concurrency token: a save writes `Version + 1` only when the expected
version still matches.

`SagaEffects` is the durable follow-up outbox. `EfSagaStore.SaveWithEffectsAsync` writes the saga
row and every effect row in one `SaveChanges` transaction, so a crash cannot persist the state
without its effects. The hosted `SagaEffectDispatcher` leases due rows across tenants, retries with exponential
backoff, and marks a row terminal after `SagaOptions.EffectMaxAttempts`. Timeouts are stored here
with a due time and handed to `IDeferredDispatcher` when due; `AddCqrsDeferredDelivery` is still
required to execute them.

Existing databases that predate progress need the two columns:

```sql
ALTER TABLE Sagas ADD CurrentState NVARCHAR(128) NOT NULL DEFAULT '';
ALTER TABLE Sagas ADD Progress NVARCHAR(MAX) NOT NULL DEFAULT '{}';
```

### Upgrading the tenant key (CQRS-154)

A database created before the tenant-key change has `Sagas` keyed by `(StateType, SagaId)`. Run
`Schema/0001.upgrade.tenant-key.sql` (SQL Server/Azure SQL) to add `TenantId`, swap the primary keys, and
rebuild the timeline/effect foreign keys. Existing rows receive the empty tenant (`N''`), so a
single-tenant deployment keeps its data; assign real tenant ids before enabling multi-tenancy.
SQLite cannot drop a primary key in place: rebuild/recreate the local test/sample database (or
rebuild the tables) and migrate rows explicitly. The script is idempotent for the column additions
and constraint swap; back up the database first.

## Retention

`AddCqrsEfSagaRetention` registers the saga archive adapter and the core hosted sweeper. Only
sagas in a machine-declared terminal state and older than the policy cutoff are archived:

```csharp
builder.Services.AddCqrsEfSagaRetention(configure: options =>
    options.AddPolicy(RetentionStoreNames.Sagas, new RetentionPolicy {
        Retention = TimeSpan.FromDays(30),
    }));
```

The `SagaArchive` table keeps the source columns plus `ArchivedAtUtc`; `EnsureCreated` creates it for tests/samples only; production should use the versioned schema scripts/manager.
Dry-run is the core default. A saga state type without a registered machine is never archived
because the store cannot prove it is terminal.

## Notes

- SQLite has a single writer; enable WAL and a busy timeout for concurrent hosts, as in the
  idempotency package.
- EF Core change tracking is reflection-based. The saga machine and dispatcher themselves are
  reflection-free and AOT-friendly; the EF store follows the package's existing AOT boundary.
- Follow-up commands, notifications, and schedules are committed with the state in `SagaEffects`.
  Delivery is at-least-once: a crash after execution but before completion replays the effect, so
  make follow-up handlers idempotent. Timeouts and compensation use the same durable state/progress
  rows.

## Related packages

- [Jeninnet.CQRS.Sagas](../packages/jeninnet-cqrs-sagas.md)
- [Jeninnet.CQRS](../packages/jeninnet-cqrs.md)
- [Jeninnet.CQRS.Idempotency](../packages/jeninnet-cqrs-idempotency.md)

## Architecture decisions

- [ADR-0004](../adr/ADR-0004-efcore-netstandard2.md)

## Links

- [Package index](../packages.md)
- [NuGet package](https://www.nuget.org/packages/Jeninnet.CQRS.Sagas.EntityFrameworkCore/)
- [Source](https://github.com/TarekNajem04/Jeninnet.CQRS/tree/main/src/Jeninnet.CQRS.Sagas.EntityFrameworkCore)
- [Package README](https://github.com/TarekNajem04/Jeninnet.CQRS/blob/main/src/Jeninnet.CQRS.Sagas.EntityFrameworkCore/README.md)
- [API reference](xref:Jeninnet.CQRS)
- [Release notes](../releases/v1.0.0-preview.2.md)
