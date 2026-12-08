--
-- Copyright (c) Jeninnet.
-- Licensed under the MIT License.
--
-- Upgrade script for pre-versioned idempotency databases (schema version stamp -> 1).
-- Target: SQL Server 2019+ / Azure SQL.
-- Idempotent: adds columns introduced after early preview schemas when missing.
-- Back up the database before running it.
--
SET XACT_ABORT ON;

IF OBJECT_ID(N'dbo.DeferredCommands', N'U') IS NOT NULL AND COL_LENGTH('dbo.DeferredCommands', 'TraceContext') IS NULL
    ALTER TABLE dbo.DeferredCommands ADD TraceContext NVARCHAR(MAX) NULL;
IF OBJECT_ID(N'dbo.DeferredCommands', N'U') IS NOT NULL AND COL_LENGTH('dbo.DeferredCommands', 'MessageVersion') IS NULL
    ALTER TABLE dbo.DeferredCommands ADD MessageVersion INT NULL;
IF OBJECT_ID(N'dbo.DeferredCommands', N'U') IS NOT NULL AND COL_LENGTH('dbo.DeferredCommands', 'RecurringKey') IS NULL
    ALTER TABLE dbo.DeferredCommands ADD RecurringKey NVARCHAR(256) NULL;
IF OBJECT_ID(N'dbo.DeferredCommands', N'U') IS NOT NULL AND COL_LENGTH('dbo.DeferredCommands', 'CronExpression') IS NULL
    ALTER TABLE dbo.DeferredCommands ADD CronExpression NVARCHAR(128) NULL;
IF OBJECT_ID(N'dbo.DeferredCommands', N'U') IS NOT NULL AND COL_LENGTH('dbo.DeferredCommands', 'TimeZoneId') IS NULL
    ALTER TABLE dbo.DeferredCommands ADD TimeZoneId NVARCHAR(128) NULL;
IF OBJECT_ID(N'dbo.DeferredCommands', N'U') IS NOT NULL AND COL_LENGTH('dbo.DeferredCommands', 'RecurringOverlap') IS NULL
    ALTER TABLE dbo.DeferredCommands ADD RecurringOverlap INT NULL;

IF OBJECT_ID(N'dbo.DeadLetters', N'U') IS NOT NULL AND COL_LENGTH('dbo.DeadLetters', 'TraceContext') IS NULL
    ALTER TABLE dbo.DeadLetters ADD TraceContext NVARCHAR(MAX) NULL;

IF OBJECT_ID(N'dbo.OutboxNotifications', N'U') IS NOT NULL AND COL_LENGTH('dbo.OutboxNotifications', 'DeliveryMode') IS NULL
    ALTER TABLE dbo.OutboxNotifications ADD DeliveryMode INT NULL;
IF OBJECT_ID(N'dbo.OutboxNotifications', N'U') IS NOT NULL AND COL_LENGTH('dbo.OutboxNotifications', 'MessageVersion') IS NULL
    ALTER TABLE dbo.OutboxNotifications ADD MessageVersion INT NULL;
IF OBJECT_ID(N'dbo.OutboxNotifications', N'U') IS NOT NULL AND COL_LENGTH('dbo.OutboxNotifications', 'TraceContext') IS NULL
    ALTER TABLE dbo.OutboxNotifications ADD TraceContext NVARCHAR(MAX) NULL;
IF OBJECT_ID(N'dbo.OutboxNotifications', N'U') IS NOT NULL AND COL_LENGTH('dbo.OutboxNotifications', 'CompletedAtUtc') IS NULL
    ALTER TABLE dbo.OutboxNotifications ADD CompletedAtUtc DATETIMEOFFSET NULL;

IF OBJECT_ID(N'dbo.ScheduledMessages', N'U') IS NOT NULL AND COL_LENGTH('dbo.ScheduledMessages', 'TraceContext') IS NULL
    ALTER TABLE dbo.ScheduledMessages ADD TraceContext NVARCHAR(MAX) NULL;

-- Request inbox / inbox / jobs / claim checks / archive tables are part of the baseline model.
-- For databases missing whole tables, use 0001.baseline.sql or IdempotencySchemaManager.MigrateAsync()
-- on a fresh database; selective table creation is intentionally not guessed here.
