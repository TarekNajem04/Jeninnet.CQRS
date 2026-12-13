//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//
namespace Jeninnet.CQRS.Transport.PostgreSql;

/// <summary>
/// PostgreSQL transport options. The table is application-owned: enable
/// <see cref="SqlTransportOptionsBase.EnsureSchema"/> only for local development or tests, and run the documented
/// migration script in production.
/// </summary>
public sealed class PostgreSqlTransportOptions : SqlTransportOptionsBase {
    /// <summary>Initializes the PostgreSQL defaults.</summary>
    public PostgreSqlTransportOptions() : base("public", "cqrs_transport_messages") {
    }
}
