//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//
#pragma warning disable RCS1261 // netstandard2.0 data providers expose synchronous disposal only.
using System.Data.Common;
using Jeninnet.CQRS.Transport.Sql;

namespace Jeninnet.CQRS.Transport.PostgreSql;

/// <summary>PostgreSQL schema, identifier, and atomic lease dialect.</summary>
internal sealed class PostgreSqlDialect : SqlQueueDialect {
    public static PostgreSqlDialect Instance { get; } = new();

    public override string Name => "PostgreSQL";

    public override string SchemaLockSql =>
        "SELECT pg_advisory_xact_lock(hashtext(@SchemaLock));";

    public override string Quote(string identifier) =>
        $"\"{identifier}\"";

    public override IReadOnlyList<string> SchemaStatements(SqlTransportSettings settings) {
        var table = QualifiedTable(settings);
        var index = $"ix_{settings.TableName}_queue";

        return [
            $"""
             CREATE TABLE IF NOT EXISTS {table} (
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
             )
             """,
            $"CREATE INDEX IF NOT EXISTS {Quote(index)} ON {table} " +
            "(queue_name, available_at_utc, locked_until_utc, sequence)",
        ];
    }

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
             UPDATE {table} AS message
             SET locked_until_utc = @LockedUntil,
                 lock_token = @LockToken,
                 delivery_count = message.delivery_count + 1
             WHERE message.sequence IN (
                 SELECT sequence
                 FROM {table}
                 WHERE queue_name = @QueueName
                   AND available_at_utc <= @Now
                   AND (locked_until_utc IS NULL OR locked_until_utc <= @Now)
                 ORDER BY sequence
                 FOR UPDATE SKIP LOCKED
                 LIMIT @BatchSize
             )
             RETURNING message.sequence, message.queue_name, message.message_id, message.message_type,
                       message.content_type, message.payload, message.correlation_id, message.causation_id,
                       message.tenant_id, message.partition_key, message.headers_json, message.message_version,
                       message.enqueued_at_utc, message.delivery_count, message.delivery_mode;
             """;

        using var command = connection.CreateCommand();
        command.CommandText = sql;
        command.CommandTimeout = settings.CommandTimeoutSeconds;
        AddParameter(command, "@BatchSize", settings.BatchSize);
        AddParameter(command, "@QueueName", queueName);
        AddParameter(command, "@Now", now.ToUnixTimeMilliseconds());
        AddParameter(command, "@LockedUntil", now.Add(settings.VisibilityTimeout).ToUnixTimeMilliseconds());
        AddParameter(command, "@LockToken", lockToken);

        using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        var messages = new List<SqlLeasedMessage>();

        while(await reader.ReadAsync(cancellationToken).ConfigureAwait(false)) {
            messages.Add(new SqlLeasedMessage(
                reader.GetInt64(0),
                reader.GetString(1),
                reader.GetString(2),
                reader.GetString(3),
                reader.GetString(4),
                reader.GetFieldValue<byte[]>(5),
                reader.IsDBNull(6) ? null : reader.GetString(6),
                reader.IsDBNull(7) ? null : reader.GetString(7),
                reader.IsDBNull(8) ? null : reader.GetString(8),
                reader.IsDBNull(9) ? null : reader.GetString(9),
                reader.GetString(10),
                reader.GetInt32(11),
                DateTimeOffset.FromUnixTimeMilliseconds(reader.GetInt64(12)),
                reader.GetInt32(13),
                reader.GetInt32(14),
                lockToken));
        }

        return messages;
    }

    private static void AddParameter(DbCommand command, string name, object value) {
        var parameter = command.CreateParameter();
        parameter.ParameterName = name;
        parameter.Value = value;
        command.Parameters.Add(parameter);
    }
}
