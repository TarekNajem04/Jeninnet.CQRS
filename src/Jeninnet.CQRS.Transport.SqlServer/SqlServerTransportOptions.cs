//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//
namespace Jeninnet.CQRS.Transport.SqlServer;

/// <summary>
/// SQL Server transport options. The table is application-owned: enable
/// <see cref="SqlTransportOptionsBase.EnsureSchema"/> only for local development or tests, and run the documented
/// migration script in production.
/// </summary>
public sealed class SqlServerTransportOptions : SqlTransportOptionsBase {
    /// <summary>Initializes the SQL Server defaults.</summary>
    public SqlServerTransportOptions() : base("dbo", "CqrsTransportMessages") {
    }
}
