//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//
using System.Data.Common;
using Jeninnet.CQRS.Transports;

namespace Jeninnet.CQRS.Transport.Sql;

/// <summary>Maps provider options into the shared queue settings and validates them once.</summary>
internal static class SqlTransportSettingsFactory {
    internal static SqlTransportSettings Create(
        string connectionString,
        string schemaName,
        string tableName,
        SqlTransportOptionsBase options,
        Func<DbConnection> connectionFactory,
        TransportNamingConvention namingConvention,
        string providerName) {
        SqlTransportValidation.Validate(connectionString, schemaName, tableName, options, providerName);

        return new SqlTransportSettings {
            ConnectionFactory = connectionFactory,
            SchemaName = schemaName,
            TableName = tableName,
            QueuePrefix = Jeninnet.CQRS.Polyfills.StringCompat.IsNullOrWhiteSpace(options.QueuePrefix)
                ? namingConvention.Prefix
                : options.QueuePrefix,
            EnsureSchema = options.EnsureSchema,
            PollInterval = options.PollInterval,
            VisibilityTimeout = options.VisibilityTimeout,
            RetryDelay = options.RetryDelay,
            MaxDeliveryCount = options.MaxDeliveryCount,
            BatchSize = options.BatchSize,
            CommandTimeoutSeconds = options.CommandTimeoutSeconds,
        };
    }
}
