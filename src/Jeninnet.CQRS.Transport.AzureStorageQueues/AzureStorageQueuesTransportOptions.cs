//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//
namespace Jeninnet.CQRS.Transport.AzureStorageQueues;

/// <summary>
/// Azure Storage Queues transport options. The queue name is derived from
/// <see cref="QueuePrefix"/> and the handler index, then sanitized to the Azure queue rules.
/// </summary>
public sealed class AzureStorageQueuesTransportOptions {
    /// <summary>Gets or sets the storage connection string. Required.</summary>
    public string ConnectionString { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the queue-name prefix. Set a unique value per application; when omitted, the
    /// registered <see cref="TransportNamingConvention.Prefix"/> is used.
    /// </summary>
    public string? QueuePrefix { get; set; }

    /// <summary>Gets or sets whether the transport creates queues on startup. Defaults to <see langword="false"/>.</summary>
    public bool EnsureQueues { get; set; }

    /// <summary>Gets or sets the idle poll interval. Defaults to 250 ms.</summary>
    public TimeSpan PollInterval { get; set; } = TimeSpan.FromMilliseconds(250);

    /// <summary>Gets or sets the receive visibility timeout. Defaults to one minute.</summary>
    public TimeSpan VisibilityTimeout { get; set; } = TimeSpan.FromMinutes(1);

    /// <summary>Gets or sets the retry visibility delay after a failed handler. Defaults to five seconds.</summary>
    public TimeSpan RetryDelay { get; set; } = TimeSpan.FromSeconds(5);

    /// <summary>Gets or sets the dequeue count at which a message is dead-lettered. Defaults to 5.</summary>
    public int MaxDeliveryCount { get; set; } = 5;

    /// <summary>
    /// Gets or sets the maximum raw JSON envelope size. The default leaves room for Azure's
    /// base64 encoding inside the 64 KiB queue-message limit.
    /// </summary>
    public int MaxMessageBytes { get; set; } = 48 * 1024;
}
