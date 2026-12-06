//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//
namespace Jeninnet.CQRS.Transport.Redis;

/// <summary>
/// Connection, consumer-group, recovery, and dead-letter options for the Redis Streams transport.
/// </summary>
public sealed class RedisTransportOptions {
    /// <summary>
    /// Gets or sets the StackExchange.Redis configuration. Supports credentials
    /// (<c>user</c>/<c>password</c>), TLS (<c>ssl=true</c>, <c>sslHost</c>), cluster endpoints, and
    /// the other options understood by <see cref="ConfigurationOptions.Parse(string)"/>.
    /// Defaults to <c>localhost:6379</c>.
    /// </summary>
    public string ConnectionString { get; set; } = "localhost:6379";

    /// <summary>
    /// Gets or sets an optional callback that customizes the parsed connection before the
    /// multiplexer is created. Use it for certificate validation, protocol selection, or other
    /// advanced TLS settings.
    /// </summary>
    public Action<ConfigurationOptions>? ConfigureConnection { get; set; }

    /// <summary>Gets or sets the client name reported to Redis. Defaults to the package name.</summary>
    public string? ClientName { get; set; }

    /// <summary>Gets or sets the logical database index. <see langword="null"/> uses the connection string value.</summary>
    public int? DefaultDatabase { get; set; }

    /// <summary>Gets or sets the initial connect and ping timeout. Defaults to 5 seconds.</summary>
    public TimeSpan ConnectTimeout { get; set; } = TimeSpan.FromSeconds(5);

    /// <summary>
    /// Gets or sets how long an unacknowledged entry must be idle before pending-entry recovery
    /// claims it. Defaults to 30 seconds.
    /// </summary>
    public TimeSpan ClaimIdleTime { get; set; } = TimeSpan.FromSeconds(30);

    /// <summary>
    /// Gets or sets how often pending-entry recovery runs. Defaults to 15 seconds. A completed scan
    /// runs again after this interval; an in-progress scan continues on the next loop.
    /// </summary>
    public TimeSpan RecoveryInterval { get; set; } = TimeSpan.FromSeconds(15);

    /// <summary>Gets or sets the delay when a read returns no entries. Defaults to 250 milliseconds.</summary>
    public TimeSpan ReadDelay { get; set; } = TimeSpan.FromMilliseconds(250);

    /// <summary>Gets or sets the delay before retrying a failed consume loop. Defaults to one second.</summary>
    public TimeSpan RetryDelay { get; set; } = TimeSpan.FromSeconds(1);

    /// <summary>Gets or sets the maximum entries read per consumer-group call. Defaults to 16.</summary>
    public int ReadCount { get; set; } = 16;

    /// <summary>
    /// Gets or sets how many handler attempts are made before the entry is written to the
    /// dead-letter stream. Defaults to 5. Only applies when <see cref="EnableDeadLetter"/> is true.
    /// </summary>
    public int MaxDeliveryAttempts { get; set; } = 5;

    /// <summary>
    /// Gets or sets whether exhausted deliveries are written to the dead-letter stream. Defaults to
    /// <see langword="true"/>.
    /// </summary>
    public bool EnableDeadLetter { get; set; } = true;

    /// <summary>Gets or sets the dead-letter stream suffix. Defaults to <c>.dlq</c>.</summary>
    public string DeadLetterStreamSuffix { get; set; } = ".dlq";

    /// <summary>
    /// Gets or sets the consumer name reported to Redis. <see langword="null"/> generates a
    /// process-unique value; set it only when it is unique per host instance.
    /// </summary>
    public string? ConsumerName { get; set; }

    /// <summary>Gets the message types this transport consumes.</summary>
    public IList<RedisSubscription> Subscriptions { get; } = [];
}

/// <summary>One message type consumed from a Redis stream.</summary>
public sealed class RedisSubscription {
    /// <summary>Gets or sets the message type to consume.</summary>
    public Type MessageType { get; set; } = typeof(object);

    /// <summary>
    /// Gets or sets an explicit stream name. <see langword="null"/> uses the configured naming
    /// convention.
    /// </summary>
    public string? Subject { get; set; }
}
