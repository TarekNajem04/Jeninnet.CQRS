//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//
namespace Jeninnet.CQRS.Transport.Nats;

/// <summary>
/// Connection, consumer, redelivery, and dead-letter options for the NATS JetStream transport.
/// </summary>
public sealed class NatsTransportOptions {
    /// <summary>Gets or sets the NATS server URL or comma-separated seed URLs. Defaults to <c>nats://localhost:4222</c>.</summary>
    public string Url { get; set; } = "nats://localhost:4222";

    /// <summary>Gets or sets the client name reported to NATS.</summary>
    public string? Name { get; set; }

    /// <summary>Gets or sets the user name for user/password authentication.</summary>
    public string? Username { get; set; }

    /// <summary>Gets or sets the password for user/password authentication.</summary>
    public string? Password { get; set; }

    /// <summary>Gets or sets the token for token authentication.</summary>
    public string? Token { get; set; }

    /// <summary>Gets or sets a NATS credentials file path.</summary>
    public string? CredentialsFile { get; set; }

    /// <summary>Gets or sets an NKey seed file path.</summary>
    public string? NKeyFile { get; set; }

    /// <summary>Gets or sets whether TLS is required. Defaults to <see langword="false"/> (opportunistic upgrade).</summary>
    public bool UseTls { get; set; }

    /// <summary>Gets or sets whether remote certificate verification is skipped. Defaults to <see langword="false"/>.</summary>
    public bool AllowInsecureTls { get; set; }

    /// <summary>Gets or sets the PEM CA certificate file path.</summary>
    public string? CaFile { get; set; }

    /// <summary>Gets or sets the PKCS#12 client certificate bundle path.</summary>
    public string? CertBundleFile { get; set; }

    /// <summary>Gets or sets the PKCS#12 client certificate bundle password.</summary>
    public string? CertBundleFilePassword { get; set; }

    /// <summary>Gets or sets the initial connect timeout. Defaults to 5 seconds.</summary>
    public TimeSpan ConnectTimeout { get; set; } = TimeSpan.FromSeconds(5);

    /// <summary>Gets or sets how long an unacknowledged delivery waits before redelivery. Defaults to 30 seconds.</summary>
    public TimeSpan AckWait { get; set; } = TimeSpan.FromSeconds(30);

    /// <summary>Gets or sets the delay before a naked failure is redelivered. Defaults to one second.</summary>
    public TimeSpan NakDelay { get; set; } = TimeSpan.FromSeconds(1);

    /// <summary>
    /// Gets or sets how many deliveries are attempted before the message is published to the
    /// dead-letter subject. Defaults to 5. Only applies when <see cref="EnableDeadLetter"/> is true.
    /// </summary>
    public int MaxDeliveryAttempts { get; set; } = 5;

    /// <summary>Gets or sets the consumer's maximum unacknowledged messages. Defaults to 16.</summary>
    public int PrefetchCount { get; set; } = 16;

    /// <summary>Gets or sets the delay before retrying a broken consume loop. Defaults to one second.</summary>
    public TimeSpan RetryDelay { get; set; } = TimeSpan.FromSeconds(1);

    /// <summary>
    /// Gets or sets whether the transport creates or updates the stream for each subject.
    /// Defaults to <see langword="true"/>.
    /// </summary>
    public bool CreateStreams { get; set; } = true;

    /// <summary>
    /// Gets or sets whether exhausted deliveries are published to the dead-letter subject.
    /// Defaults to <see langword="true"/>.
    /// </summary>
    public bool EnableDeadLetter { get; set; } = true;

    /// <summary>Gets or sets the dead-letter subject suffix. Defaults to <c>.dlq</c>.</summary>
    public string DeadLetterSubjectSuffix { get; set; } = ".dlq";

    /// <summary>Gets the message types this transport consumes.</summary>
    public IList<NatsSubscription> Subscriptions { get; } = [];
}

/// <summary>One message type consumed from a NATS JetStream stream.</summary>
public sealed class NatsSubscription {
    /// <summary>Gets or sets the message type to consume.</summary>
    public Type MessageType { get; set; } = typeof(object);

    /// <summary>
    /// Gets or sets an explicit subject. <see langword="null"/> uses the configured naming
    /// convention.
    /// </summary>
    public string? Subject { get; set; }
}
