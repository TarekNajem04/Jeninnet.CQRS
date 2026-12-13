//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//
namespace Jeninnet.CQRS.Transports;

/// <summary>Shared constructor initialization for the broker transports.</summary>
internal static class BrokerTransportInitialization {
    internal static BrokerTransportParts Create(
        IMessageSerializer serializer,
        IEnumerable<IMessageTransportHandler>? handlers,
        TransportNamingConvention namingConvention,
        ReceiveFilterPipeline? receivePipeline,
        MessageObserverInvoker? observers,
        bool partitionFallsBackToTenant = true) {
        var payloadSerializer = serializer ?? throw new ArgumentNullException(nameof(serializer));
        var naming = namingConvention ?? throw new ArgumentNullException(nameof(namingConvention));

        return new BrokerTransportParts(
            handlers?.ToArray() ?? [],
            naming,
            receivePipeline,
            observers,
            TransportEnvelopeBuilders.ForBroker(payloadSerializer, naming.Describe, partitionFallsBackToTenant));
    }
}

/// <summary>Initialized broker transport parts.</summary>
internal sealed record BrokerTransportParts(
    IMessageTransportHandler[] Handlers,
    TransportNamingConvention NamingConvention,
    ReceiveFilterPipeline? ReceivePipeline,
    MessageObserverInvoker? Observers,
    TransportEnvelopeBuilder Envelopes);
