--
-- Copyright (c) Jeninnet.
-- Part of the Jeninnet Platform.
-- Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
-- Licensed under the MIT License.
--
-- CQRS-154: add the tenant id to the saga identity.
--
-- Target: SQL Server 2019+ / Azure SQL, after the CQRS-153 SagaEffects table exists.
-- The script is idempotent for the column additions and constraint swaps. Back up the database
-- before running it. SQLite users must recreate the schema (EnsureCreated) or rebuild the tables;
-- SQLite cannot drop a primary key in place.
--
SET XACT_ABORT ON;
BEGIN TRANSACTION;

IF COL_LENGTH('dbo.Sagas', 'TenantId') IS NULL
    ALTER TABLE dbo.Sagas ADD TenantId NVARCHAR(128) NOT NULL CONSTRAINT DF_Sagas_TenantId DEFAULT N'';

IF COL_LENGTH('dbo.SagaArchive', 'TenantId') IS NULL
    ALTER TABLE dbo.SagaArchive ADD TenantId NVARCHAR(128) NOT NULL CONSTRAINT DF_SagaArchive_TenantId DEFAULT N'';

IF COL_LENGTH('dbo.SagaTimeline', 'TenantId') IS NULL
    ALTER TABLE dbo.SagaTimeline ADD TenantId NVARCHAR(128) NOT NULL CONSTRAINT DF_SagaTimeline_TenantId DEFAULT N'';

-- The timeline and effects foreign keys point at the old two-column key.
IF OBJECT_ID('dbo.FK_SagaTimeline_Sagas_StateType_SagaId', 'F') IS NOT NULL
    ALTER TABLE dbo.SagaTimeline DROP CONSTRAINT FK_SagaTimeline_Sagas_StateType_SagaId;

IF OBJECT_ID('dbo.FK_SagaEffects_Sagas_StateType_SagaId', 'F') IS NOT NULL
    ALTER TABLE dbo.SagaEffects DROP CONSTRAINT FK_SagaEffects_Sagas_StateType_SagaId;

IF OBJECT_ID('dbo.PK_Sagas', 'PK') IS NOT NULL
    ALTER TABLE dbo.Sagas DROP CONSTRAINT PK_Sagas;

ALTER TABLE dbo.Sagas
    ADD CONSTRAINT PK_Sagas PRIMARY KEY (TenantId, StateType, SagaId);

IF OBJECT_ID('dbo.PK_SagaArchive', 'PK') IS NOT NULL
    ALTER TABLE dbo.SagaArchive DROP CONSTRAINT PK_SagaArchive;

ALTER TABLE dbo.SagaArchive
    ADD CONSTRAINT PK_SagaArchive PRIMARY KEY (TenantId, StateType, SagaId, ArchivedAtUtc);

IF OBJECT_ID('dbo.IX_SagaTimeline_StateType_SagaId_TimestampUtc', 'IX') IS NOT NULL
    DROP INDEX IX_SagaTimeline_StateType_SagaId_TimestampUtc ON dbo.SagaTimeline;

CREATE INDEX IX_SagaTimeline_TenantId_StateType_SagaId_TimestampUtc
    ON dbo.SagaTimeline (TenantId, StateType, SagaId, TimestampUtc);

ALTER TABLE dbo.SagaTimeline
    ADD CONSTRAINT FK_SagaTimeline_Sagas_TenantId_StateType_SagaId
    FOREIGN KEY (TenantId, StateType, SagaId)
    REFERENCES dbo.Sagas (TenantId, StateType, SagaId)
    ON DELETE CASCADE;

ALTER TABLE dbo.SagaEffects
    ADD CONSTRAINT FK_SagaEffects_Sagas_TenantId_StateType_SagaId
    FOREIGN KEY (TenantId, StateType, SagaId)
    REFERENCES dbo.Sagas (TenantId, StateType, SagaId)
    ON DELETE CASCADE;

COMMIT TRANSACTION;
