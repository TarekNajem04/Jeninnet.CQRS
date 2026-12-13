//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//
namespace Jeninnet.CQRS.Transports;

/// <summary>Shared envelope and observer handling for a broker send or publish.</summary>
internal static class BrokerProduce {
    internal static Task OperationAsync(
        BrokerOperation operation,
        object message,
        Type messageType,
        TransportMessageOptions? options,
        TransportDeliveryMode deliveryMode,
        CancellationToken cancellationToken) {
        var envelope = operation.Envelopes.Create(message, messageType, options, deliveryMode);

        return deliveryMode is TransportDeliveryMode.Send
            ? TransportOperation.SendAsync(operation.Observers, message, messageType, envelope, ct => operation.Send(envelope, ct), cancellationToken)
            : TransportOperation.PublishAsync(operation.Observers, message, messageType, envelope, ct => operation.Send(envelope, ct), cancellationToken);
    }
}

/// <summary>The envelope and observer dependencies of one broker send or publish.</summary>
internal readonly record struct BrokerOperation(
    TransportEnvelopeBuilder Envelopes,
    MessageObserverInvoker? Observers,
    Func<TransportEnvelope, CancellationToken, Task> Send);
