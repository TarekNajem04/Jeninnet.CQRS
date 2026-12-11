//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//
using System.Text.RegularExpressions;

namespace Jeninnet.CQRS.Transport.Sql;

/// <summary>Shared option validation for the SQL Server and PostgreSQL transports.</summary>
internal static class SqlTransportValidation {
    internal static void Validate(
        string connectionString,
        string schemaName,
        string tableName,
        SqlTransportOptionsBase options,
        string providerName) {
        if(Jeninnet.CQRS.Polyfills.StringCompat.IsNullOrWhiteSpace(connectionString)) {
            throw new ArgumentException($"A {providerName} connection string is required.", nameof(options));
        }

        if(!IsIdentifier(schemaName)) {
            throw new ArgumentException("The schema name must be a simple SQL identifier.", nameof(options));
        }

        if(!IsIdentifier(tableName)) {
            throw new ArgumentException("The table name must be a simple SQL identifier.", nameof(options));
        }

        if(options.PollInterval <= TimeSpan.Zero ||
           options.VisibilityTimeout <= TimeSpan.Zero ||
           options.RetryDelay < TimeSpan.Zero) {
            throw new ArgumentOutOfRangeException(nameof(options), "Poll and visibility timeouts must be greater than zero; retry delay must not be negative.");
        }

        if(options.MaxDeliveryCount < 1 || options.BatchSize < 1 || options.CommandTimeoutSeconds < 1) {
            throw new ArgumentOutOfRangeException(nameof(options), "MaxDeliveryCount, BatchSize, and CommandTimeoutSeconds must be at least 1.");
        }
    }

    private static bool IsIdentifier(string value) =>
        !string.IsNullOrWhiteSpace(value) &&
        Regex.IsMatch(value, "^[A-Za-z_][A-Za-z0-9_]*$", RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1));
}
