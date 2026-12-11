//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//
using System.Data.Common;

namespace Jeninnet.CQRS.Transport.Sql;

/// <summary>One row leased from the SQL queue for a single handler attempt.</summary>
internal sealed record SqlLeasedMessage(
    long Sequence,
    string QueueName,
    string MessageId,
    string MessageType,
    string ContentType,
    byte[] Payload,
    string? CorrelationId,
    string? CausationId,
    string? TenantId,
    string? PartitionKey,
    string HeadersJson,
    int MessageVersion,
    DateTimeOffset EnqueuedAtUtc,
    int DeliveryCount,
    int DeliveryMode,
    string LockToken);

/// <summary>
/// Provider-specific SQL text and row-claim behavior. Column names and parameter names are shared;
/// only identifiers, schema creation, and the atomic lease statement differ.
/// </summary>
internal abstract class SqlQueueDialect {
    private const string Columns =
        "queue_name, message_id, message_type, content_type, payload, correlation_id, causation_id, " +
        "tenant_id, partition_key, headers_json, message_version, enqueued_at_utc, available_at_utc, " +
        "delivery_count, delivery_mode";

    private const string Parameters =
        "@QueueName, @MessageId, @MessageType, @ContentType, @Payload, @CorrelationId, @CausationId, " +
        "@TenantId, @PartitionKey, @HeadersJson, @MessageVersion, @EnqueuedAtUtc, @AvailableAtUtc, " +
        "@DeliveryCount, @DeliveryMode";

    public abstract string Name { get; }

    public abstract string Quote(string identifier);

    public abstract IReadOnlyList<string> SchemaStatements(SqlTransportSettings settings);

    /// <summary>
    /// SQL that takes an exclusive lock scoped to the current transaction, preventing concurrent
    /// application instances from racing table/index creation. The lock must release on commit.
    /// </summary>
    public abstract string SchemaLockSql { get; }

    public abstract Task<IReadOnlyList<SqlLeasedMessage>> LeaseAsync(
        DbConnection connection,
        SqlTransportSettings settings,
        string queueName,
        string lockToken,
        DateTimeOffset now,
        CancellationToken cancellationToken);

    public string QualifiedTable(SqlTransportSettings settings) =>
        $"{Quote(settings.SchemaName)}.{Quote(settings.TableName)}";

    public string InsertSql(SqlTransportSettings settings) =>
        $"INSERT INTO {QualifiedTable(settings)} ({Columns}) VALUES ({Parameters})";

    public string CompleteSql(SqlTransportSettings settings) =>
        $"DELETE FROM {QualifiedTable(settings)} WHERE sequence = @Sequence AND queue_name = @QueueName AND lock_token = @LockToken";

    /// <summary>
    /// Extends the lease of a row this consumer still owns. Used while a long handler runs so the
    /// row is not re-leased by another consumer.
    /// </summary>
    public string RenewSql(SqlTransportSettings settings) =>
        $"UPDATE {QualifiedTable(settings)} SET locked_until_utc = @LockedUntilUtc " +
        "WHERE sequence = @Sequence AND queue_name = @QueueName AND lock_token = @LockToken";

    public string AbandonSql(SqlTransportSettings settings) =>
        $"UPDATE {QualifiedTable(settings)} SET locked_until_utc = NULL, lock_token = NULL, available_at_utc = @AvailableAtUtc " +
        "WHERE sequence = @Sequence AND queue_name = @QueueName AND lock_token = @LockToken";

    protected static async Task<IReadOnlyList<SqlLeasedMessage>> ExecuteLeaseAsync(
        DbConnection connection,
        string sql,
        SqlTransportSettings settings,
        string queueName,
        string lockToken,
        DateTimeOffset now,
        CancellationToken cancellationToken) {
#if NET8_0_OR_GREATER
        await using var command = connection.CreateCommand();
#else
#pragma warning disable RCS1261 // DbCommand has no IAsyncDisposable on netstandard2.0.
        using var command = connection.CreateCommand();
#pragma warning restore RCS1261
#endif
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

    protected static async Task<IReadOnlyList<SqlLeasedMessage>> ReadLeasedMessagesAsync(
        DbCommand command,
        string lockToken,
        CancellationToken cancellationToken) {
#if NET8_0_OR_GREATER
        await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
#else
#pragma warning disable RCS1261 // DbDataReader has no IAsyncDisposable on netstandard2.0.
        using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
#pragma warning restore RCS1261
#endif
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
}
