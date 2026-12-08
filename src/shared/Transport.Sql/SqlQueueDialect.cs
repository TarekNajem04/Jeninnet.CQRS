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
}
