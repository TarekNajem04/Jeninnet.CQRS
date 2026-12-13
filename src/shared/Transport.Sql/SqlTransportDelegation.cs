//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//
namespace Jeninnet.CQRS.Transport.Sql;

/// <summary>Shared delegation to the provider-neutral SQL queue engine.</summary>
internal static class SqlTransportDelegation {
    internal static Task StartAsync(SqlQueueTransport inner, CancellationToken cancellationToken) =>
        inner.StartAsync(cancellationToken);

    internal static Task StopAsync(SqlQueueTransport inner, CancellationToken cancellationToken) =>
        inner.StopAsync(cancellationToken);

    internal static Task ProduceAsync(
        SqlQueueTransport inner,
        object message,
        Type messageType,
        TransportMessageOptions? options,
        TransportDeliveryMode deliveryMode,
        CancellationToken cancellationToken) =>
        deliveryMode is TransportDeliveryMode.Send
            ? inner.SendAsync(message, messageType, options, cancellationToken)
            : inner.PublishAsync(message, messageType, options, cancellationToken);
}
