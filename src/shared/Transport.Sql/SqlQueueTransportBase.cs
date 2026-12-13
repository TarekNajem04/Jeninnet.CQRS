//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//
namespace Jeninnet.CQRS.Transport.Sql;

/// <summary>
/// Shared lifecycle and produce delegation for the provider-specific SQL queue transports. The
/// concrete adapter owns options and dialect construction; this base keeps the transport contract
/// identical across SQL Server and PostgreSQL.
/// </summary>
public abstract class SqlQueueTransportBase : BrokerTransportBase {
    private readonly SqlQueueTransport _inner;

    /// <summary>Initializes the transport over the shared SQL queue engine.</summary>
    /// <param name="inner">The configured SQL queue engine.</param>
    private protected SqlQueueTransportBase(SqlQueueTransport inner) {
        _inner = inner ?? throw new ArgumentNullException(nameof(inner));
    }

    /// <inheritdoc />
    public override Task StartAsync(CancellationToken cancellationToken = default) =>
        SqlTransportDelegation.StartAsync(_inner, cancellationToken);

    /// <inheritdoc />
    public override Task StopAsync(CancellationToken cancellationToken = default) =>
        SqlTransportDelegation.StopAsync(_inner, cancellationToken);

    /// <inheritdoc />
    protected override Task ProduceAsync(
        object message,
        Type messageType,
        TransportMessageOptions? options,
        TransportDeliveryMode deliveryMode,
        CancellationToken cancellationToken) =>
        SqlTransportDelegation.ProduceAsync(_inner, message, messageType, options, deliveryMode, cancellationToken);
}
