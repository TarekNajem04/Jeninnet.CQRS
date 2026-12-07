//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//
namespace Jeninnet.CQRS.Transport.PostgreSql;

/// <summary>
/// PostgreSQL transport options. The table is application-owned: enable
/// <see cref="EnsureSchema"/> only for local development or tests, and run the documented
/// migration script in production.
/// </summary>
public sealed class PostgreSqlTransportOptions {
    /// <summary>Gets or sets the PostgreSQL connection string. Required.</summary>
    public string ConnectionString { get; set; } = string.Empty;

    /// <summary>Gets or sets the schema that owns the queue table. Defaults to <c>public</c>.</summary>
    public string SchemaName { get; set; } = "public";

    /// <summary>Gets or sets the queue table name. Defaults to <c>cqrs_transport_messages</c>.</summary>
    public string TableName { get; set; } = "cqrs_transport_messages";

    /// <summary>
    /// Gets or sets the queue-name prefix. Set a unique value per application; when omitted, the
    /// registered <see cref="TransportNamingConvention.Prefix"/> is used.
    /// </summary>
    public string? QueuePrefix { get; set; }

    /// <summary>Gets or sets whether the transport creates the table/index on startup. Defaults to <see langword="false"/>.</summary>
    public bool EnsureSchema { get; set; }

    /// <summary>Gets or sets the idle poll interval. Defaults to 250 ms.</summary>
    public TimeSpan PollInterval { get; set; } = TimeSpan.FromMilliseconds(250);

    /// <summary>Gets or sets the row lease/visibility timeout. Defaults to one minute.</summary>
    public TimeSpan VisibilityTimeout { get; set; } = TimeSpan.FromMinutes(1);

    /// <summary>Gets or sets the retry delay after a failed handler. Defaults to five seconds.</summary>
    public TimeSpan RetryDelay { get; set; } = TimeSpan.FromSeconds(5);

    /// <summary>Gets or sets the delivery count at which a row is dead-lettered. Defaults to 5.</summary>
    public int MaxDeliveryCount { get; set; } = 5;

    /// <summary>Gets or sets the maximum rows leased per poll. Defaults to 1.</summary>
    public int BatchSize { get; set; } = 1;

    /// <summary>Gets or sets the command timeout in seconds. Defaults to 30.</summary>
    public int CommandTimeoutSeconds { get; set; } = 30;
}
