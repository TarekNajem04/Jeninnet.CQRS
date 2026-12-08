--
-- Copyright (c) Jeninnet.
-- Licensed under the MIT License.
--
-- Baseline schema for Jeninnet.CQRS.Sagas.EntityFrameworkCore (schema version 1).
-- Target: SQL Server 2019+ / Azure SQL. Matches the EF Core model (including CQRS-153 effect outbox
-- and CQRS-154 tenant-scoped saga identity). Prefer SagaSchemaManager.MigrateAsync() for fresh
-- databases; this script is the reviewable SQL equivalent.
--
SET XACT_ABORT ON;

IF OBJECT_ID(N'dbo.__CqrsSchemaVersions', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.__CqrsSchemaVersions (
        Component NVARCHAR(256) NOT NULL CONSTRAINT PK___CqrsSchemaVersions PRIMARY KEY,
        [Version] INT NOT NULL,
        AppliedAtUtc DATETIMEOFFSET NOT NULL
    );
END

IF OBJECT_ID(N'dbo.Sagas', N'U') IS NULL
CREATE TABLE dbo.Sagas (
    TenantId NVARCHAR(128) NOT NULL CONSTRAINT DF_Sagas_TenantId DEFAULT N'',
    SagaId NVARCHAR(256) NOT NULL,
    StateType NVARCHAR(1024) NOT NULL,
    [State] VARBINARY(MAX) NOT NULL,
    CurrentState NVARCHAR(128) NOT NULL,
    Progress NVARCHAR(MAX) NOT NULL CONSTRAINT DF_Sagas_Progress DEFAULT N'{}',
    [Version] BIGINT NOT NULL,
    CreatedAtUtc DATETIMEOFFSET NOT NULL,
    UpdatedAtUtc DATETIMEOFFSET NOT NULL,
    CONSTRAINT PK_Sagas PRIMARY KEY (TenantId, StateType, SagaId)
);
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_Sagas_UpdatedAtUtc' AND object_id = OBJECT_ID(N'dbo.Sagas'))
    CREATE INDEX IX_Sagas_UpdatedAtUtc ON dbo.Sagas (UpdatedAtUtc);

IF OBJECT_ID(N'dbo.SagaTimeline', N'U') IS NULL
CREATE TABLE dbo.SagaTimeline (
    TenantId NVARCHAR(128) NOT NULL CONSTRAINT DF_SagaTimeline_TenantId DEFAULT N'',
    Id BIGINT IDENTITY(1,1) NOT NULL CONSTRAINT PK_SagaTimeline PRIMARY KEY,
    SagaId NVARCHAR(256) NOT NULL,
    StateType NVARCHAR(1024) NOT NULL,
    TimestampUtc DATETIMEOFFSET NOT NULL,
    Kind INT NOT NULL,
    FromState NVARCHAR(128) NULL,
    ToState NVARCHAR(128) NULL,
    MessageType NVARCHAR(1024) NULL,
    [Status] NVARCHAR(32) NULL,
    [Version] BIGINT NULL,
    IsTimeout BIT NOT NULL CONSTRAINT DF_SagaTimeline_IsTimeout DEFAULT CAST(0 AS bit),
    StepId NVARCHAR(512) NULL,
    ErrorType NVARCHAR(1024) NULL,
    ErrorMessage NVARCHAR(2048) NULL,
    CONSTRAINT FK_SagaTimeline_Sagas FOREIGN KEY (TenantId, StateType, SagaId)
        REFERENCES dbo.Sagas (TenantId, StateType, SagaId) ON DELETE CASCADE
);
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_SagaTimeline_TenantId_StateType_SagaId_TimestampUtc' AND object_id = OBJECT_ID(N'dbo.SagaTimeline'))
    CREATE INDEX IX_SagaTimeline_TenantId_StateType_SagaId_TimestampUtc ON dbo.SagaTimeline (TenantId, StateType, SagaId, TimestampUtc);

IF OBJECT_ID(N'dbo.SagaArchive', N'U') IS NULL
CREATE TABLE dbo.SagaArchive (
    TenantId NVARCHAR(128) NOT NULL CONSTRAINT DF_SagaArchive_TenantId DEFAULT N'',
    SagaId NVARCHAR(256) NOT NULL,
    StateType NVARCHAR(1024) NOT NULL,
    [State] VARBINARY(MAX) NOT NULL,
    CurrentState NVARCHAR(128) NOT NULL,
    Progress NVARCHAR(MAX) NOT NULL CONSTRAINT DF_SagaArchive_Progress DEFAULT N'{}',
    [Version] BIGINT NOT NULL,
    CreatedAtUtc DATETIMEOFFSET NOT NULL,
    UpdatedAtUtc DATETIMEOFFSET NOT NULL,
    ArchivedAtUtc DATETIMEOFFSET NOT NULL,
    CONSTRAINT PK_SagaArchive PRIMARY KEY (TenantId, StateType, SagaId, ArchivedAtUtc)
);
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_SagaArchive_ArchivedAtUtc' AND object_id = OBJECT_ID(N'dbo.SagaArchive'))
    CREATE INDEX IX_SagaArchive_ArchivedAtUtc ON dbo.SagaArchive (ArchivedAtUtc);

IF OBJECT_ID(N'dbo.RoutingSlips', N'U') IS NULL
CREATE TABLE dbo.RoutingSlips (
    SlipId NVARCHAR(128) NOT NULL CONSTRAINT PK_RoutingSlips PRIMARY KEY,
    DefinitionName NVARCHAR(256) NOT NULL,
    ArgumentsType NVARCHAR(1024) NOT NULL,
    ArgumentsPayload VARBINARY(MAX) NOT NULL,
    [Status] INT NOT NULL,
    NextStepIndex INT NOT NULL,
    CompletedSteps NVARCHAR(MAX) NOT NULL,
    CompensatedSteps NVARCHAR(MAX) NOT NULL,
    FailedStep NVARCHAR(256) NULL,
    FailureErrorType NVARCHAR(1024) NULL,
    FailureErrorMessage NVARCHAR(2048) NULL,
    CompensationErrorType NVARCHAR(1024) NULL,
    CompensationErrorMessage NVARCHAR(2048) NULL,
    TenantId NVARCHAR(128) NULL,
    [Version] BIGINT NOT NULL,
    CreatedAtUtc DATETIMEOFFSET NOT NULL,
    UpdatedAtUtc DATETIMEOFFSET NOT NULL
);
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_RoutingSlips_DefinitionName' AND object_id = OBJECT_ID(N'dbo.RoutingSlips'))
    CREATE INDEX IX_RoutingSlips_DefinitionName ON dbo.RoutingSlips (DefinitionName);
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_RoutingSlips_Status' AND object_id = OBJECT_ID(N'dbo.RoutingSlips'))
    CREATE INDEX IX_RoutingSlips_Status ON dbo.RoutingSlips ([Status]);
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_RoutingSlips_UpdatedAtUtc' AND object_id = OBJECT_ID(N'dbo.RoutingSlips'))
    CREATE INDEX IX_RoutingSlips_UpdatedAtUtc ON dbo.RoutingSlips (UpdatedAtUtc);

IF OBJECT_ID(N'dbo.SagaEffects', N'U') IS NULL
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
    CONSTRAINT PK_SagaEffects PRIMARY KEY (TenantId, [Key]),
    CONSTRAINT FK_SagaEffects_Sagas FOREIGN KEY (TenantId, StateType, SagaId)
        REFERENCES dbo.Sagas (TenantId, StateType, SagaId) ON DELETE CASCADE
);
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_SagaEffects_NextAttemptUtc_LeaseExpiresAtUtc' AND object_id = OBJECT_ID(N'dbo.SagaEffects'))
    CREATE INDEX IX_SagaEffects_NextAttemptUtc_LeaseExpiresAtUtc ON dbo.SagaEffects (NextAttemptUtc, LeaseExpiresAtUtc);
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_SagaEffects_SagaId_StateType' AND object_id = OBJECT_ID(N'dbo.SagaEffects'))
    CREATE INDEX IX_SagaEffects_SagaId_StateType ON dbo.SagaEffects (SagaId, StateType);
-- Effect keys are random GUIDs, so they are unique across tenants (mirrors the EF unique index).
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_SagaEffects_Key' AND object_id = OBJECT_ID(N'dbo.SagaEffects'))
    CREATE UNIQUE INDEX IX_SagaEffects_Key ON dbo.SagaEffects ([Key]);
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_SagaEffects_TenantId_StateType_SagaId' AND object_id = OBJECT_ID(N'dbo.SagaEffects'))
    CREATE INDEX IX_SagaEffects_TenantId_StateType_SagaId ON dbo.SagaEffects (TenantId, StateType, SagaId);

IF NOT EXISTS (SELECT 1 FROM dbo.__CqrsSchemaVersions WHERE Component = N'Jeninnet.CQRS.Sagas.EntityFrameworkCore')
    INSERT INTO dbo.__CqrsSchemaVersions (Component, [Version], AppliedAtUtc)
    VALUES (N'Jeninnet.CQRS.Sagas.EntityFrameworkCore', 1, SYSDATETIMEOFFSET());
