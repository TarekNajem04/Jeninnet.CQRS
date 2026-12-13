//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//
namespace Jeninnet.CQRS.Transport.Sql;

/// <summary>
/// Common queue-table options shared by the SQL Server and PostgreSQL transports. The table is
/// application-owned: enable <see cref="EnsureSchema"/> only for local development or tests.
/// </summary>
public abstract class SqlTransportOptionsBase {
    /// <summary>Initializes the provider-specific schema and table defaults.</summary>
    /// <param name="schemaName">The default schema name.</param>
    /// <param name="tableName">The default queue table name.</param>
    protected SqlTransportOptionsBase(string schemaName, string tableName) {
        SchemaName = schemaName;
        TableName = tableName;
    }

    /// <summary>Gets or sets the provider connection string. Required.</summary>
    public string ConnectionString { get; set; } = string.Empty;

    /// <summary>Gets or sets the schema that owns the queue table.</summary>
    public string SchemaName { get; set; }

    /// <summary>Gets or sets the queue table name.</summary>
    public string TableName { get; set; }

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
