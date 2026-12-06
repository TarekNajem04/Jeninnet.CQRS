//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//
namespace Jeninnet.CQRS.Outbox;

/// <summary>
/// Optional delivery metadata for an outbox row. Notification outbox rows keep their historical
/// publish semantics; command rows choose point-to-point send or fan-out publish.
/// </summary>
public interface IOutboxDelivery {
    /// <summary>Gets how the relay delivers the row to the transport.</summary>
    TransportDeliveryMode DeliveryMode { get; }
}
