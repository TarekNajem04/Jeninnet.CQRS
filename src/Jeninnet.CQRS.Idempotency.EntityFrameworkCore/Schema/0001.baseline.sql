--
-- Copyright (c) Jeninnet.
-- Licensed under the MIT License.
--
-- Baseline schema for Jeninnet.CQRS.Idempotency.EntityFrameworkCore (schema version 1).
-- Target: SQL Server 2019+ / Azure SQL. Matches the EF Core model in IdempotencyDbContext.
-- Prefer IdempotencySchemaManager.MigrateAsync() (uses EF model create script for SQL Server) or
-- apply this script during deployment. Review types/indexes before production use.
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

IF OBJECT_ID(N'dbo.Records', N'U') IS NULL
CREATE TABLE dbo.Records (
    TenantId NVARCHAR(128) NOT NULL CONSTRAINT DF_Records_TenantId DEFAULT N'',
    [Key] NVARCHAR(256) NOT NULL,
    ResponseType NVARCHAR(1024) NOT NULL,
    Payload NVARCHAR(MAX) NOT NULL,
    ClaimCheckKey NVARCHAR(256) NULL,
    StoredAtUtc DATETIMEOFFSET NOT NULL,
    ExpiresAtUtc DATETIMEOFFSET NULL,
    LeaseOwner NVARCHAR(256) NULL,
    LeaseExpiresAtUtc DATETIMEOFFSET NULL,
    [Version] BIGINT NOT NULL CONSTRAINT DF_Records_Version DEFAULT 0,
    CONSTRAINT PK_Records PRIMARY KEY (TenantId, [Key])
);
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_Records_ExpiresAtUtc' AND object_id = OBJECT_ID(N'dbo.Records'))
    CREATE INDEX IX_Records_ExpiresAtUtc ON dbo.Records (ExpiresAtUtc);
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_Records_LeaseExpiresAtUtc' AND object_id = OBJECT_ID(N'dbo.Records'))
    CREATE INDEX IX_Records_LeaseExpiresAtUtc ON dbo.Records (LeaseExpiresAtUtc);

IF OBJECT_ID(N'dbo.DeferredCommands', N'U') IS NULL
CREATE TABLE dbo.DeferredCommands (
    TenantId NVARCHAR(128) NOT NULL CONSTRAINT DF_DeferredCommands_TenantId DEFAULT N'',
    [Key] NVARCHAR(256) NOT NULL,
    CommandType NVARCHAR(1024) NOT NULL,
    Payload NVARCHAR(MAX) NOT NULL,
    TraceContext NVARCHAR(MAX) NULL,
    MessageVersion INT NULL,
    RecurringKey NVARCHAR(256) NULL,
    CronExpression NVARCHAR(128) NULL,
    TimeZoneId NVARCHAR(128) NULL,
    RecurringOverlap INT NULL,
    ClaimCheckKey NVARCHAR(256) NULL,
    DueUtc DATETIMEOFFSET NOT NULL,
    StoredAtUtc DATETIMEOFFSET NOT NULL,
    ExpiresAtUtc DATETIMEOFFSET NULL,
    [Version] BIGINT NOT NULL CONSTRAINT DF_DeferredCommands_Version DEFAULT 0,
    CONSTRAINT PK_DeferredCommands PRIMARY KEY (TenantId, [Key])
);
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_DeferredCommands_DueUtc' AND object_id = OBJECT_ID(N'dbo.DeferredCommands'))
    CREATE INDEX IX_DeferredCommands_DueUtc ON dbo.DeferredCommands (DueUtc);
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_DeferredCommands_ExpiresAtUtc' AND object_id = OBJECT_ID(N'dbo.DeferredCommands'))
    CREATE INDEX IX_DeferredCommands_ExpiresAtUtc ON dbo.DeferredCommands (ExpiresAtUtc);

IF OBJECT_ID(N'dbo.DeadLetters', N'U') IS NULL
CREATE TABLE dbo.DeadLetters (
    [Key] NVARCHAR(256) NOT NULL CONSTRAINT PK_DeadLetters PRIMARY KEY,
    TenantId NVARCHAR(128) NOT NULL CONSTRAINT DF_DeadLetters_TenantId DEFAULT N'',
    CommandType NVARCHAR(1024) NOT NULL,
    Payload NVARCHAR(MAX) NOT NULL,
    TraceContext NVARCHAR(MAX) NULL,
    ClaimCheckKey NVARCHAR(256) NULL,
    DueUtc DATETIMEOFFSET NOT NULL,
    ExpiresAtUtc DATETIMEOFFSET NULL,
    Attempts INT NOT NULL,
    LastErrorType NVARCHAR(1024) NOT NULL,
    LastErrorMessage NVARCHAR(2048) NOT NULL,
    FirstFailedAtUtc DATETIMEOFFSET NOT NULL,
    LastFailedAtUtc DATETIMEOFFSET NOT NULL
);
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_DeadLetters_LastFailedAtUtc' AND object_id = OBJECT_ID(N'dbo.DeadLetters'))
    CREATE INDEX IX_DeadLetters_LastFailedAtUtc ON dbo.DeadLetters (LastFailedAtUtc);

IF OBJECT_ID(N'dbo.OutboxNotifications', N'U') IS NULL
CREATE TABLE dbo.OutboxNotifications (
    [Key] NVARCHAR(256) NOT NULL CONSTRAINT PK_OutboxNotifications PRIMARY KEY,
    TenantId NVARCHAR(128) NOT NULL CONSTRAINT DF_OutboxNotifications_TenantId DEFAULT N'',
    NotificationType NVARCHAR(1024) NOT NULL,
    Payload NVARCHAR(MAX) NOT NULL,
    DeliveryMode INT NULL,
    MessageVersion INT NULL,
    TraceContext NVARCHAR(MAX) NULL,
    ClaimCheckKey NVARCHAR(256) NULL,
    StagedAtUtc DATETIMEOFFSET NOT NULL,
    CompletedAtUtc DATETIMEOFFSET NULL,
    LeaseOwner NVARCHAR(256) NULL,
    LeaseExpiresAtUtc DATETIMEOFFSET NULL,
    Attempts INT NOT NULL CONSTRAINT DF_OutboxNotifications_Attempts DEFAULT 0,
    NextAttemptUtc DATETIMEOFFSET NULL,
    LastErrorType NVARCHAR(1024) NULL,
    LastErrorMessage NVARCHAR(2048) NULL,
    [Version] BIGINT NOT NULL CONSTRAINT DF_OutboxNotifications_Version DEFAULT 0
);
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_OutboxNotifications_StagedAtUtc' AND object_id = OBJECT_ID(N'dbo.OutboxNotifications'))
    CREATE INDEX IX_OutboxNotifications_StagedAtUtc ON dbo.OutboxNotifications (StagedAtUtc);
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_OutboxNotifications_LeaseExpiresAtUtc' AND object_id = OBJECT_ID(N'dbo.OutboxNotifications'))
    CREATE INDEX IX_OutboxNotifications_LeaseExpiresAtUtc ON dbo.OutboxNotifications (LeaseExpiresAtUtc);
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_OutboxNotifications_NextAttemptUtc' AND object_id = OBJECT_ID(N'dbo.OutboxNotifications'))
    CREATE INDEX IX_OutboxNotifications_NextAttemptUtc ON dbo.OutboxNotifications (NextAttemptUtc);

IF OBJECT_ID(N'dbo.RequestInbox', N'U') IS NULL
CREATE TABLE dbo.RequestInbox (
    RequestId NVARCHAR(256) NOT NULL CONSTRAINT PK_RequestInbox PRIMARY KEY,
    TenantId NVARCHAR(128) NOT NULL CONSTRAINT DF_RequestInbox_TenantId DEFAULT N'',
    RequestType NVARCHAR(1024) NOT NULL,
    ResponseType NVARCHAR(1024) NOT NULL,
    Mode INT NOT NULL,
    CreatedAtUtc DATETIMEOFFSET NOT NULL,
    ExpiresAtUtc DATETIMEOFFSET NOT NULL
);
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_RequestInbox_ExpiresAtUtc' AND object_id = OBJECT_ID(N'dbo.RequestInbox'))
    CREATE INDEX IX_RequestInbox_ExpiresAtUtc ON dbo.RequestInbox (ExpiresAtUtc);

IF OBJECT_ID(N'dbo.ScheduledMessages', N'U') IS NULL
CREATE TABLE dbo.ScheduledMessages (
    TenantId NVARCHAR(128) NOT NULL CONSTRAINT DF_ScheduledMessages_TenantId DEFAULT N'',
    [Key] NVARCHAR(256) NOT NULL,
    MessageType NVARCHAR(1024) NOT NULL,
    ContentType NVARCHAR(256) NOT NULL,
    Payload VARBINARY(MAX) NOT NULL,
    TraceContext NVARCHAR(MAX) NULL,
    Kind INT NOT NULL,
    NextRunUtc DATETIMEOFFSET NOT NULL,
    NextRunTicks BIGINT NOT NULL,
    CreatedAtUtc DATETIMEOFFSET NOT NULL,
    UpdatedAtUtc DATETIMEOFFSET NOT NULL,
    CronExpression NVARCHAR(128) NULL,
    TimeZoneId NVARCHAR(128) NULL,
    Attempts INT NOT NULL CONSTRAINT DF_ScheduledMessages_Attempts DEFAULT 0,
    [Version] BIGINT NOT NULL CONSTRAINT DF_ScheduledMessages_Version DEFAULT 0,
    LeaseOwner NVARCHAR(256) NULL,
    LeaseExpiresAtUtc DATETIMEOFFSET NULL,
    LeaseExpiresTicks BIGINT NULL,
    LastErrorType NVARCHAR(1024) NULL,
    LastErrorMessage NVARCHAR(2048) NULL,
    CONSTRAINT PK_ScheduledMessages PRIMARY KEY (TenantId, [Key])
);
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_ScheduledMessages_NextRunUtc' AND object_id = OBJECT_ID(N'dbo.ScheduledMessages'))
    CREATE INDEX IX_ScheduledMessages_NextRunUtc ON dbo.ScheduledMessages (NextRunUtc);
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_ScheduledMessages_NextRunTicks' AND object_id = OBJECT_ID(N'dbo.ScheduledMessages'))
    CREATE INDEX IX_ScheduledMessages_NextRunTicks ON dbo.ScheduledMessages (NextRunTicks);
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_ScheduledMessages_LeaseExpiresTicks' AND object_id = OBJECT_ID(N'dbo.ScheduledMessages'))
    CREATE INDEX IX_ScheduledMessages_LeaseExpiresTicks ON dbo.ScheduledMessages (LeaseExpiresTicks);

IF OBJECT_ID(N'dbo.SchedulerLeaders', N'U') IS NULL
CREATE TABLE dbo.SchedulerLeaders (
    Scope NVARCHAR(128) NOT NULL CONSTRAINT PK_SchedulerLeaders PRIMARY KEY,
    Owner NVARCHAR(256) NOT NULL,
    RenewedAtUtc DATETIMEOFFSET NOT NULL,
    ExpiresAtUtc DATETIMEOFFSET NOT NULL,
    ExpiresAtTicks BIGINT NOT NULL,
    [Version] BIGINT NOT NULL CONSTRAINT DF_SchedulerLeaders_Version DEFAULT 0,
    UpdatedAtUtc DATETIMEOFFSET NOT NULL
);
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_SchedulerLeaders_ExpiresAtTicks' AND object_id = OBJECT_ID(N'dbo.SchedulerLeaders'))
    CREATE INDEX IX_SchedulerLeaders_ExpiresAtTicks ON dbo.SchedulerLeaders (ExpiresAtTicks);

IF OBJECT_ID(N'dbo.Inbox', N'U') IS NULL
CREATE TABLE dbo.Inbox (
    TenantId NVARCHAR(128) NOT NULL CONSTRAINT DF_Inbox_TenantId DEFAULT N'',
    MessageId NVARCHAR(256) NOT NULL,
    ReceivedAtUtc DATETIMEOFFSET NOT NULL,
    ProcessedAtUtc DATETIMEOFFSET NULL,
    ResultHash NVARCHAR(128) NULL,
    ExpiresAtUtc DATETIMEOFFSET NULL,
    [Version] BIGINT NOT NULL CONSTRAINT DF_Inbox_Version DEFAULT 0,
    CONSTRAINT PK_Inbox PRIMARY KEY (TenantId, MessageId)
);
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_Inbox_ProcessedAtUtc' AND object_id = OBJECT_ID(N'dbo.Inbox'))
    CREATE INDEX IX_Inbox_ProcessedAtUtc ON dbo.Inbox (ProcessedAtUtc);
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_Inbox_ExpiresAtUtc' AND object_id = OBJECT_ID(N'dbo.Inbox'))
    CREATE INDEX IX_Inbox_ExpiresAtUtc ON dbo.Inbox (ExpiresAtUtc);

IF OBJECT_ID(N'dbo.Jobs', N'U') IS NULL
CREATE TABLE dbo.Jobs (
    JobId NVARCHAR(64) NOT NULL CONSTRAINT PK_Jobs PRIMARY KEY,
    JobType NVARCHAR(1024) NOT NULL,
    Payload VARBINARY(MAX) NOT NULL,
    TenantId NVARCHAR(128) NOT NULL CONSTRAINT DF_Jobs_TenantId DEFAULT N'',
    [Status] INT NOT NULL,
    Progress INT NOT NULL CONSTRAINT DF_Jobs_Progress DEFAULT 0,
    Attempts INT NOT NULL CONSTRAINT DF_Jobs_Attempts DEFAULT 0,
    MaxAttempts INT NOT NULL CONSTRAINT DF_Jobs_MaxAttempts DEFAULT 0,
    CreatedAtUtc DATETIMEOFFSET NOT NULL,
    UpdatedAtUtc DATETIMEOFFSET NOT NULL,
    NextAttemptUtc DATETIMEOFFSET NOT NULL,
    StartedAtUtc DATETIMEOFFSET NULL,
    CompletedAtUtc DATETIMEOFFSET NULL,
    LeaseOwner NVARCHAR(256) NULL,
    LeaseExpiresAtUtc DATETIMEOFFSET NULL,
    CancellationRequested BIT NOT NULL CONSTRAINT DF_Jobs_CancellationRequested DEFAULT CAST(0 AS bit),
    LastErrorType NVARCHAR(1024) NULL,
    LastErrorMessage NVARCHAR(2048) NULL,
    [Version] BIGINT NOT NULL CONSTRAINT DF_Jobs_Version DEFAULT 0
);
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_Jobs_Status' AND object_id = OBJECT_ID(N'dbo.Jobs'))
    CREATE INDEX IX_Jobs_Status ON dbo.Jobs ([Status]);
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_Jobs_NextAttemptUtc' AND object_id = OBJECT_ID(N'dbo.Jobs'))
    CREATE INDEX IX_Jobs_NextAttemptUtc ON dbo.Jobs (NextAttemptUtc);
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_Jobs_LeaseExpiresAtUtc' AND object_id = OBJECT_ID(N'dbo.Jobs'))
    CREATE INDEX IX_Jobs_LeaseExpiresAtUtc ON dbo.Jobs (LeaseExpiresAtUtc);
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_Jobs_CompletedAtUtc' AND object_id = OBJECT_ID(N'dbo.Jobs'))
    CREATE INDEX IX_Jobs_CompletedAtUtc ON dbo.Jobs (CompletedAtUtc);

IF OBJECT_ID(N'dbo.ClaimChecks', N'U') IS NULL
CREATE TABLE dbo.ClaimChecks (
    [Key] NVARCHAR(256) NOT NULL CONSTRAINT PK_ClaimChecks PRIMARY KEY,
    ContentType NVARCHAR(256) NOT NULL,
    Payload VARBINARY(MAX) NOT NULL,
    CreatedAtUtc DATETIMEOFFSET NOT NULL
);

IF OBJECT_ID(N'dbo.InboxArchive', N'U') IS NULL
CREATE TABLE dbo.InboxArchive (
    TenantId NVARCHAR(128) NOT NULL CONSTRAINT DF_InboxArchive_TenantId DEFAULT N'',
    MessageId NVARCHAR(256) NOT NULL,
    ReceivedAtUtc DATETIMEOFFSET NOT NULL,
    ProcessedAtUtc DATETIMEOFFSET NULL,
    ResultHash NVARCHAR(128) NULL,
    ExpiresAtUtc DATETIMEOFFSET NULL,
    [Version] BIGINT NOT NULL,
    ArchivedAtUtc DATETIMEOFFSET NOT NULL,
    CONSTRAINT PK_InboxArchive PRIMARY KEY (TenantId, MessageId, ArchivedAtUtc)
);
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_InboxArchive_ArchivedAtUtc' AND object_id = OBJECT_ID(N'dbo.InboxArchive'))
    CREATE INDEX IX_InboxArchive_ArchivedAtUtc ON dbo.InboxArchive (ArchivedAtUtc);

IF OBJECT_ID(N'dbo.DeadLetterArchive', N'U') IS NULL
CREATE TABLE dbo.DeadLetterArchive (
    [Key] NVARCHAR(256) NOT NULL,
    ArchivedAtUtc DATETIMEOFFSET NOT NULL,
    TenantId NVARCHAR(128) NOT NULL CONSTRAINT DF_DeadLetterArchive_TenantId DEFAULT N'',
    CommandType NVARCHAR(1024) NOT NULL,
    Payload NVARCHAR(MAX) NOT NULL,
    ClaimCheckKey NVARCHAR(256) NULL,
    DueUtc DATETIMEOFFSET NOT NULL,
    ExpiresAtUtc DATETIMEOFFSET NULL,
    Attempts INT NOT NULL,
    LastErrorType NVARCHAR(1024) NOT NULL,
    LastErrorMessage NVARCHAR(2048) NOT NULL,
    FirstFailedAtUtc DATETIMEOFFSET NOT NULL,
    LastFailedAtUtc DATETIMEOFFSET NOT NULL,
    CONSTRAINT PK_DeadLetterArchive PRIMARY KEY ([Key], ArchivedAtUtc)
);
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_DeadLetterArchive_ArchivedAtUtc' AND object_id = OBJECT_ID(N'dbo.DeadLetterArchive'))
    CREATE INDEX IX_DeadLetterArchive_ArchivedAtUtc ON dbo.DeadLetterArchive (ArchivedAtUtc);

IF OBJECT_ID(N'dbo.JobArchive', N'U') IS NULL
CREATE TABLE dbo.JobArchive (
    JobId NVARCHAR(64) NOT NULL,
    ArchivedAtUtc DATETIMEOFFSET NOT NULL,
    JobType NVARCHAR(1024) NOT NULL,
    Payload VARBINARY(MAX) NOT NULL,
    TenantId NVARCHAR(128) NOT NULL CONSTRAINT DF_JobArchive_TenantId DEFAULT N'',
    [Status] INT NOT NULL,
    Progress INT NOT NULL,
    Attempts INT NOT NULL,
    MaxAttempts INT NOT NULL,
    CreatedAtUtc DATETIMEOFFSET NOT NULL,
    UpdatedAtUtc DATETIMEOFFSET NOT NULL,
    NextAttemptUtc DATETIMEOFFSET NOT NULL,
    StartedAtUtc DATETIMEOFFSET NULL,
    CompletedAtUtc DATETIMEOFFSET NULL,
    LeaseOwner NVARCHAR(256) NULL,
    LeaseExpiresAtUtc DATETIMEOFFSET NULL,
    CancellationRequested BIT NOT NULL,
    LastErrorType NVARCHAR(1024) NULL,
    LastErrorMessage NVARCHAR(2048) NULL,
    [Version] BIGINT NOT NULL,
    CONSTRAINT PK_JobArchive PRIMARY KEY (JobId, ArchivedAtUtc)
);
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_JobArchive_ArchivedAtUtc' AND object_id = OBJECT_ID(N'dbo.JobArchive'))
    CREATE INDEX IX_JobArchive_ArchivedAtUtc ON dbo.JobArchive (ArchivedAtUtc);

IF OBJECT_ID(N'dbo.OutboxArchive', N'U') IS NULL
CREATE TABLE dbo.OutboxArchive (
    [Key] NVARCHAR(256) NOT NULL,
    ArchivedAtUtc DATETIMEOFFSET NOT NULL,
    TenantId NVARCHAR(128) NOT NULL CONSTRAINT DF_OutboxArchive_TenantId DEFAULT N'',
    NotificationType NVARCHAR(1024) NOT NULL,
    Payload NVARCHAR(MAX) NOT NULL,
    ClaimCheckKey NVARCHAR(256) NULL,
    StagedAtUtc DATETIMEOFFSET NOT NULL,
    LeaseOwner NVARCHAR(256) NULL,
    LeaseExpiresAtUtc DATETIMEOFFSET NULL,
    Attempts INT NOT NULL,
    NextAttemptUtc DATETIMEOFFSET NULL,
    LastErrorType NVARCHAR(1024) NULL,
    LastErrorMessage NVARCHAR(2048) NULL,
    [Version] BIGINT NOT NULL,
    CompletedAtUtc DATETIMEOFFSET NULL,
    CONSTRAINT PK_OutboxArchive PRIMARY KEY ([Key], ArchivedAtUtc)
);
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_OutboxArchive_ArchivedAtUtc' AND object_id = OBJECT_ID(N'dbo.OutboxArchive'))
    CREATE INDEX IX_OutboxArchive_ArchivedAtUtc ON dbo.OutboxArchive (ArchivedAtUtc);

IF NOT EXISTS (SELECT 1 FROM dbo.__CqrsSchemaVersions WHERE Component = N'Jeninnet.CQRS.Idempotency.EntityFrameworkCore')
    INSERT INTO dbo.__CqrsSchemaVersions (Component, [Version], AppliedAtUtc)
    VALUES (N'Jeninnet.CQRS.Idempotency.EntityFrameworkCore', 1, SYSDATETIMEOFFSET());
