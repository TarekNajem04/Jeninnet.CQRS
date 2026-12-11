//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//
using Jeninnet.CQRS.Transport.Sql;

namespace Jeninnet.CQRS.Transport.PostgreSql;

/// <summary>
/// PostgreSQL transport options. The table is application-owned: enable
/// <see cref="SqlTransportOptionsBase.EnsureSchema"/> only for local development or tests, and run the documented
/// migration script in production.
/// </summary>
public sealed class PostgreSqlTransportOptions : SqlTransportOptionsBase {
    /// <summary>Gets or sets the PostgreSQL connection string. Required.</summary>
    public string ConnectionString { get; set; } = string.Empty;

    /// <summary>Gets or sets the schema that owns the queue table. Defaults to <c>public</c>.</summary>
    public string SchemaName { get; set; } = "public";

    /// <summary>Gets or sets the queue table name. Defaults to <c>cqrs_transport_messages</c>.</summary>
    public string TableName { get; set; } = "cqrs_transport_messages";
}
