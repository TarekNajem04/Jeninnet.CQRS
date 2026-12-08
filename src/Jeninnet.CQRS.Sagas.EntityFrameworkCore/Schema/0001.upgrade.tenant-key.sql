--
-- Copyright (c) Jeninnet.
-- Licensed under the MIT License.
--
-- Upgrade script for pre-tenant-key saga databases (schema version stamp -> 1).
-- Target: SQL Server 2019+ / Azure SQL.
-- Idempotent: safe to re-run and safe on databases created by any earlier preview shape.
-- Back up the database before running it.
-- SQLite cannot drop a primary key in place; rebuild the local test/sample database instead.
--
SET XACT_ABORT ON;
BEGIN TRANSACTION;

-- 1) Tenant identity columns. The tables exist in every preview shape that reaches this script.
IF COL_LENGTH('dbo.Sagas', 'TenantId') IS NULL
    ALTER TABLE dbo.Sagas ADD TenantId NVARCHAR(128) NOT NULL CONSTRAINT DF_Sagas_TenantId DEFAULT N'';

IF OBJECT_ID(N'dbo.SagaArchive', N'U') IS NOT NULL AND COL_LENGTH('dbo.SagaArchive', 'TenantId') IS NULL
    ALTER TABLE dbo.SagaArchive ADD TenantId NVARCHAR(128) NOT NULL CONSTRAINT DF_SagaArchive_TenantId DEFAULT N'';

IF COL_LENGTH('dbo.SagaTimeline', 'TenantId') IS NULL
    ALTER TABLE dbo.SagaTimeline ADD TenantId NVARCHAR(128) NOT NULL CONSTRAINT DF_SagaTimeline_TenantId DEFAULT N'';

-- 2) SagaEffects was introduced after the earliest preview schemas; create it when missing.
IF OBJECT_ID(N'dbo.SagaEffects', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.SagaEffects (
        TenantId NVARCHAR(128) NOT NULL CONSTRAINT DF_SagaEffects_TenantId DEFAULT N'',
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
        [Version] BIGINT NOT NULL,
        CONSTRAINT PK_SagaEffects PRIMARY KEY (TenantId, [Key])
    );
END

-- 3) Drop every foreign key that points at Sagas before the primary key is rebuilt. The constraint
--    names differ between EF-created and script-created databases, so resolve them dynamically.
DECLARE @dropForeignKeys NVARCHAR(MAX) = N'';
SELECT @dropForeignKeys = @dropForeignKeys
    + N'ALTER TABLE ' + QUOTENAME(OBJECT_SCHEMA_NAME(parent_object_id)) + N'.'
    + QUOTENAME(OBJECT_NAME(parent_object_id)) + N' DROP CONSTRAINT ' + QUOTENAME(name) + N';'
FROM sys.foreign_keys
WHERE referenced_object_id = OBJECT_ID(N'dbo.Sagas')
  AND parent_object_id IN (OBJECT_ID(N'dbo.SagaTimeline'), OBJECT_ID(N'dbo.SagaEffects'));

IF @dropForeignKeys <> N''
    EXEC sp_executesql @dropForeignKeys;

-- 4) Rebuild the primary keys with the tenant column. The constraint name is resolved from the
--    catalog so EF-created and script-created databases both upgrade.
DECLARE @pkSagas SYSNAME = (
    SELECT name FROM sys.key_constraints
    WHERE parent_object_id = OBJECT_ID(N'dbo.Sagas') AND type = 'PK');

IF @pkSagas IS NOT NULL
BEGIN
    DECLARE @dropPkSagas NVARCHAR(MAX) = N'ALTER TABLE dbo.Sagas DROP CONSTRAINT ' + QUOTENAME(@pkSagas);
    EXEC sp_executesql @dropPkSagas;
END

ALTER TABLE dbo.Sagas ADD CONSTRAINT PK_Sagas PRIMARY KEY (TenantId, StateType, SagaId);

IF OBJECT_ID(N'dbo.SagaArchive', N'U') IS NOT NULL
BEGIN
    DECLARE @pkSagaArchive SYSNAME = (
        SELECT name FROM sys.key_constraints
        WHERE parent_object_id = OBJECT_ID(N'dbo.SagaArchive') AND type = 'PK');

    IF @pkSagaArchive IS NOT NULL
    BEGIN
        DECLARE @dropPkSagaArchive NVARCHAR(MAX) = N'ALTER TABLE dbo.SagaArchive DROP CONSTRAINT ' + QUOTENAME(@pkSagaArchive);
        EXEC sp_executesql @dropPkSagaArchive;
    END

    ALTER TABLE dbo.SagaArchive ADD CONSTRAINT PK_SagaArchive PRIMARY KEY (TenantId, StateType, SagaId, ArchivedAtUtc);

    IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_SagaArchive_ArchivedAtUtc' AND object_id = OBJECT_ID(N'dbo.SagaArchive'))
        CREATE INDEX IX_SagaArchive_ArchivedAtUtc ON dbo.SagaArchive (ArchivedAtUtc);
END

-- 5) Timeline index: replace the pre-tenant index with the tenant-scoped one.
IF EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_SagaTimeline_StateType_SagaId_TimestampUtc' AND object_id = OBJECT_ID(N'dbo.SagaTimeline'))
    DROP INDEX IX_SagaTimeline_StateType_SagaId_TimestampUtc ON dbo.SagaTimeline;
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_SagaTimeline_TenantId_StateType_SagaId_TimestampUtc' AND object_id = OBJECT_ID(N'dbo.SagaTimeline'))
    CREATE INDEX IX_SagaTimeline_TenantId_StateType_SagaId_TimestampUtc ON dbo.SagaTimeline (TenantId, StateType, SagaId, TimestampUtc);

-- 6) Indexes declared by the current EF model. Effect keys are random GUIDs, so the unique index
--    is tenant-safe.
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_SagaEffects_NextAttemptUtc_LeaseExpiresAtUtc' AND object_id = OBJECT_ID(N'dbo.SagaEffects'))
    CREATE INDEX IX_SagaEffects_NextAttemptUtc_LeaseExpiresAtUtc ON dbo.SagaEffects (NextAttemptUtc, LeaseExpiresAtUtc);
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_SagaEffects_SagaId_StateType' AND object_id = OBJECT_ID(N'dbo.SagaEffects'))
    CREATE INDEX IX_SagaEffects_SagaId_StateType ON dbo.SagaEffects (SagaId, StateType);
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_SagaEffects_Key' AND object_id = OBJECT_ID(N'dbo.SagaEffects'))
    CREATE UNIQUE INDEX IX_SagaEffects_Key ON dbo.SagaEffects ([Key]);
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_SagaEffects_TenantId_StateType_SagaId' AND object_id = OBJECT_ID(N'dbo.SagaEffects'))
    CREATE INDEX IX_SagaEffects_TenantId_StateType_SagaId ON dbo.SagaEffects (TenantId, StateType, SagaId);
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_Sagas_UpdatedAtUtc' AND object_id = OBJECT_ID(N'dbo.Sagas'))
    CREATE INDEX IX_Sagas_UpdatedAtUtc ON dbo.Sagas (UpdatedAtUtc);

-- 7) Restore the cascade foreign keys on the tenant-scoped key.
IF NOT EXISTS (SELECT 1 FROM sys.foreign_keys WHERE name = 'FK_SagaTimeline_Sagas' AND parent_object_id = OBJECT_ID(N'dbo.SagaTimeline'))
    ALTER TABLE dbo.SagaTimeline
        ADD CONSTRAINT FK_SagaTimeline_Sagas
        FOREIGN KEY (TenantId, StateType, SagaId)
        REFERENCES dbo.Sagas (TenantId, StateType, SagaId)
        ON DELETE CASCADE;

IF NOT EXISTS (SELECT 1 FROM sys.foreign_keys WHERE name = 'FK_SagaEffects_Sagas' AND parent_object_id = OBJECT_ID(N'dbo.SagaEffects'))
    ALTER TABLE dbo.SagaEffects
        ADD CONSTRAINT FK_SagaEffects_Sagas
        FOREIGN KEY (TenantId, StateType, SagaId)
        REFERENCES dbo.Sagas (TenantId, StateType, SagaId)
        ON DELETE CASCADE;

COMMIT TRANSACTION;
