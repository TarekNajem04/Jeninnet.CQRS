//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//
namespace Jeninnet.CQRS.Transport.GooglePubSub;

/// <summary>
/// Connection, subscription, ordering, and dead-letter options for the Google Cloud Pub/Sub
/// transport.
/// </summary>
public sealed class GooglePubSubTransportOptions {
    /// <summary>Gets or sets the Google Cloud project id. Required.</summary>
    public string ProjectId { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets an optional Pub/Sub emulator endpoint such as <c>localhost:8085</c>. When set,
    /// the clients use insecure HTTP/2 and skip credentials; the endpoint must expose the Pub/Sub
    /// gRPC API.
    /// </summary>
    public string? EmulatorHost { get; set; }

    /// <summary>
    /// Gets or sets an optional custom service endpoint. Ignored when <see cref="EmulatorHost"/> is
    /// set.
    /// </summary>
    public string? Endpoint { get; set; }

    /// <summary>Gets or sets an optional service-account JSON credentials file path.</summary>
    public string? CredentialsPath { get; set; }

    /// <summary>Gets or sets optional service-account JSON credentials as a string.</summary>
    public string? JsonCredentials { get; set; }

    /// <summary>
    /// Gets or sets whether subscriptions request message ordering. Ordering keys come from the
    /// envelope partition key. Defaults to <see langword="false"/>.
    /// </summary>
    public bool EnableMessageOrdering { get; set; }

    /// <summary>
    /// Gets or sets the subscription acknowledgement deadline in seconds. Defaults to 60; valid
    /// values are 10 through 600.
    /// </summary>
    public int AckDeadlineSeconds { get; set; } = 60;

    /// <summary>Gets or sets the maximum messages per pull. Defaults to 16; valid values are 1 through 1000.</summary>
    public int ReadCount { get; set; } = 16;

    /// <summary>Gets or sets the delay when a pull returns no messages. Defaults to 250 milliseconds.</summary>
    public TimeSpan ReadDelay { get; set; } = TimeSpan.FromMilliseconds(250);

    /// <summary>Gets or sets the delay before retrying a failed consume loop. Defaults to one second.</summary>
    public TimeSpan RetryDelay { get; set; } = TimeSpan.FromSeconds(1);

    /// <summary>
    /// Gets or sets the maximum delivery attempts before Pub/Sub forwards a message to the
    /// dead-letter topic. Defaults to 5; Pub/Sub accepts 5 through 100.
    /// </summary>
    public int MaxDeliveryAttempts { get; set; } = 5;

    /// <summary>
    /// Gets or sets whether subscriptions configure a dead-letter topic. Defaults to
    /// <see langword="true"/>.
    /// </summary>
    public bool EnableDeadLetter { get; set; } = true;

    /// <summary>Gets or sets the dead-letter topic id suffix. Defaults to <c>-dlq</c>.</summary>
    public string DeadLetterTopicSuffix { get; set; } = "-dlq";

    /// <summary>
    /// Gets or sets whether the transport creates topics and subscriptions. Defaults to
    /// <see langword="true"/>; set to <see langword="false"/> when the topology is managed
    /// externally.
    /// </summary>
    public bool CreateTopology { get; set; } = true;

    /// <summary>Gets the message types this transport consumes.</summary>
    public IList<GooglePubSubSubscription> Subscriptions { get; } = [];
}

/// <summary>One message type consumed from a Google Cloud Pub/Sub topic.</summary>
public sealed class GooglePubSubSubscription {
    /// <summary>Gets or sets the message type to consume.</summary>
    public Type MessageType { get; set; } = typeof(object);

    /// <summary>
    /// Gets or sets an explicit topic id. <see langword="null"/> uses the configured naming
    /// convention.
    /// </summary>
    public string? Subject { get; set; }
}
