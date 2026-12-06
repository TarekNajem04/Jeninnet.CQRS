//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//
namespace Jeninnet.CQRS.Outbox;

/// <summary>
/// Options for staging a command in the transactional outbox.
/// </summary>
public sealed class OutboxCommandOptions {
    /// <summary>
    /// Gets or sets whether the row is sent point-to-point or published to every subscriber.
    /// Defaults to <see cref="TransportDeliveryMode.Send"/>.
    /// </summary>
    public TransportDeliveryMode DeliveryMode { get; set; } = TransportDeliveryMode.Send;

    /// <summary>
    /// Gets or sets the message schema version written to the transport envelope. Defaults to 1.
    /// Set this when the command declares a higher <c>[MessageVersion]</c>.
    /// </summary>
    public int MessageVersion { get; set; } = 1;
}
