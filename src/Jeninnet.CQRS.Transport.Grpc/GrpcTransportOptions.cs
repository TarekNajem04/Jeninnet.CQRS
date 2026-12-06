//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//
namespace Jeninnet.CQRS.Transport.Grpc;

/// <summary>Connection, subscription, deadline, and metadata options for the gRPC transport.</summary>
public sealed class GrpcTransportOptions {
    /// <summary>Gets or sets the gRPC endpoint address. Defaults to <c>https://localhost:5001</c>.</summary>
    public string Address { get; set; } = "https://localhost:5001";

    /// <summary>
    /// Gets or sets the subscriber id prefix. <see langword="null"/> generates a process-unique
    /// value so two hosts do not share the same subscription identity.
    /// </summary>
    public string? SubscriberId { get; set; }

    /// <summary>
    /// Gets or sets the unary call deadline. Defaults to 30 seconds; <see langword="null"/> or
    /// <see cref="Timeout.InfiniteTimeSpan"/> disables the deadline.
    /// </summary>
    public TimeSpan? Deadline { get; set; } = TimeSpan.FromSeconds(30);

    /// <summary>Gets or sets how long startup waits for subscription streams to become ready. Defaults to 10 seconds.</summary>
    public TimeSpan ConnectTimeout { get; set; } = TimeSpan.FromSeconds(10);

    /// <summary>Gets or sets the delay before a broken subscription stream reconnects. Defaults to one second.</summary>
    public TimeSpan RetryDelay { get; set; } = TimeSpan.FromSeconds(1);

    /// <summary>
    /// Gets the metadata sent with every call. Use it for authorization or tracing headers. Keys
    /// are matched case-insensitively.
    /// </summary>
    public IDictionary<string, string> Metadata { get; } = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Gets or sets an optional channel customizer. Use it to select an HTTP handler for h2c,
    /// configure TLS, or set channel credentials.
    /// </summary>
    public Action<GrpcChannelOptions>? ConfigureChannel { get; set; }

    /// <summary>Gets the message types this client consumes.</summary>
    public IList<GrpcSubscription> Subscriptions { get; } = [];
}

/// <summary>One message type consumed from the gRPC server.</summary>
public sealed class GrpcSubscription {
    /// <summary>Gets or sets the message type to consume.</summary>
    public Type MessageType { get; set; } = typeof(object);

    /// <summary>
    /// Gets or sets an explicit subject. <see langword="null"/> uses the configured naming
    /// convention.
    /// </summary>
    public string? Subject { get; set; }
}
