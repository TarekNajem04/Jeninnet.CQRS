//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//
#pragma warning disable RCS1261 // netstandard2.0 data providers expose synchronous disposal only.

namespace Jeninnet.CQRS.Transport.SqlServer;

/// <summary>SQL Server schema, identifier, and atomic lease dialect.</summary>
internal sealed class SqlServerDialect : SqlQueueDialect {
    public static SqlServerDialect Instance { get; } = new();

    public override string Name => "SQL Server";

    public override string SchemaLockSql =>
        "DECLARE @result int; EXEC @result = sp_getapplock @Resource = @SchemaLock, @LockMode = 'Exclusive', @LockOwner = 'Transaction', @LockTimeout = 30000;";

    public override string Quote(string identifier) =>
        $"[{identifier}]";

    public override IReadOnlyList<string> SchemaStatements(SqlTransportSettings settings) {
        var table = QualifiedTable(settings);
        var index = $"IX_{settings.TableName}_queue";

        return [
            $"""
             IF OBJECT_ID(N'{table}', N'U') IS NULL
             BEGIN
                 CREATE TABLE {table} (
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
             END
             """,
            $"""
             IF NOT EXISTS (
                 SELECT 1 FROM sys.indexes
                 WHERE name = N'{index}' AND object_id = OBJECT_ID(N'{table}'))
             BEGIN
                 CREATE INDEX {Quote(index)} ON {table}
                     (queue_name, available_at_utc, locked_until_utc, sequence);
             END
             """,
        ];
    }

    [System.Diagnostics.CodeAnalysis.SuppressMessage(
        "Security",
        "S2077:SQL queries should not be constructed from strings",
        Justification = "Schema and table identifiers are validated by the provider options and quoted before the transport starts; the queue name and all values are parameterized.")]
    public override async Task<IReadOnlyList<SqlLeasedMessage>> LeaseAsync(
        DbConnection connection,
        SqlTransportSettings settings,
        string queueName,
        string lockToken,
        DateTimeOffset now,
        CancellationToken cancellationToken) {
        var table = QualifiedTable(settings);
        var sql =
            $"""
             ;WITH next AS (
                 SELECT TOP (@BatchSize) *
                 FROM {table} WITH (READPAST, ROWLOCK, UPDLOCK)
                 WHERE queue_name = @QueueName
                   AND available_at_utc <= @Now
                   AND (locked_until_utc IS NULL OR locked_until_utc <= @Now)
                 ORDER BY sequence
             )
             UPDATE next
             SET locked_until_utc = @LockedUntil,
                 lock_token = @LockToken,
                 delivery_count = delivery_count + 1
             OUTPUT inserted.sequence, inserted.queue_name, inserted.message_id, inserted.message_type,
                    inserted.content_type, inserted.payload, inserted.correlation_id, inserted.causation_id,
                    inserted.tenant_id, inserted.partition_key, inserted.headers_json, inserted.message_version,
                    inserted.enqueued_at_utc, inserted.delivery_count, inserted.delivery_mode;
             """;

        using var command = connection.CreateCommand();
        command.CommandText = sql;
        command.CommandTimeout = settings.CommandTimeoutSeconds;
        AddParameter(command, "@BatchSize", settings.BatchSize);
        AddParameter(command, "@QueueName", queueName);
        AddParameter(command, "@Now", now.ToUnixTimeMilliseconds());
        AddParameter(command, "@LockedUntil", now.Add(settings.VisibilityTimeout).ToUnixTimeMilliseconds());
        AddParameter(command, "@LockToken", lockToken);

        return await ReadLeasedMessagesAsync(command, lockToken, cancellationToken).ConfigureAwait(false);
    }

    private static void AddParameter(DbCommand command, string name, object value) {
        var parameter = command.CreateParameter();
        parameter.ParameterName = name;
        parameter.Value = value;
        command.Parameters.Add(parameter);
    }
}
