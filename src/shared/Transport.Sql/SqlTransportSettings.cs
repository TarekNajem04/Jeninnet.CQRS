//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//
using System.Data.Common;

namespace Jeninnet.CQRS.Transport.Sql;

/// <summary>
/// Provider-neutral settings for the SQL queue transport. Provider packages validate and map
/// their public options into this shape.
/// </summary>
internal sealed class SqlTransportSettings {
    public Func<DbConnection> ConnectionFactory { get; init; } = null!;

    public string SchemaName { get; init; } = string.Empty;

    public string TableName { get; init; } = string.Empty;

    public string QueuePrefix { get; init; } = string.Empty;

    public bool EnsureSchema { get; init; }

    public TimeSpan PollInterval { get; init; } = TimeSpan.FromMilliseconds(250);

    public TimeSpan VisibilityTimeout { get; init; } = TimeSpan.FromMinutes(1);

    public TimeSpan RetryDelay { get; init; } = TimeSpan.FromSeconds(5);

    public int MaxDeliveryCount { get; init; } = 5;

    public int BatchSize { get; init; } = 1;

    public int CommandTimeoutSeconds { get; init; } = 30;
}
