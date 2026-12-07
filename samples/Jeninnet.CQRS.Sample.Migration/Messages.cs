//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//
namespace Jeninnet.CQRS.Sample.Migration;

public sealed record PlaceOrder(string OrderId) : ICommand<string>;

public sealed record GetOrder(string OrderId) : IQuery<OrderView>;

public sealed record OrderView(string OrderId, string Status);

public sealed record OrderPlaced(string OrderId) : INotification;

public sealed record PaymentTaken(string OrderId, string PaymentId) : INotification;

public sealed record PaymentFailed(string OrderId, string Reason) : INotification;

public sealed record PaymentTimedOut(string OrderId) : INotification;

public sealed record ReserveStock(string OrderId) : ICommand;

public sealed record ReleaseStock(string OrderId) : ICommand;

public sealed record ShipOrder(string OrderId) : ICommand;

public sealed class PlaceOrderHandler(ICqrsBroker broker) : ICommandHandler<PlaceOrder, string> {
    public async Task<string> HandleAsync(PlaceOrder command, CancellationToken cancellationToken) {
        await broker.PublishAsync(new OrderPlaced(command.OrderId), cancellationToken).ConfigureAwait(false);

        return command.OrderId;
    }
}

public sealed class GetOrderHandler(MigrationLog log) : IQueryHandler<GetOrder, OrderView> {
    public Task<OrderView> HandleAsync(GetOrder query, CancellationToken cancellationToken) {
        var status = log.ShippedOrders.Contains(query.OrderId, StringComparer.Ordinal)
            ? "Completed"
            : "AwaitingPayment";

        return Task.FromResult(new OrderView(query.OrderId, status));
    }
}

public sealed class OrderPlacedHandler(MigrationLog log) : INotificationHandler<OrderPlaced> {
    public Task HandleAsync(OrderPlaced notification, CancellationToken cancellationToken) {
        log.Notifications.Add(notification.OrderId);

        return Task.CompletedTask;
    }
}

public sealed class ReserveStockHandler(MigrationLog log) : ICommandHandler<ReserveStock> {
    public Task<Unit> HandleAsync(ReserveStock command, CancellationToken cancellationToken) {
        log.FollowUps.Add($"ReserveStock:{command.OrderId}");

        return Task.FromResult(Unit.Value);
    }
}

public sealed class ReleaseStockHandler(MigrationLog log) : ICommandHandler<ReleaseStock> {
    public Task<Unit> HandleAsync(ReleaseStock command, CancellationToken cancellationToken) {
        log.FollowUps.Add($"ReleaseStock:{command.OrderId}");

        return Task.FromResult(Unit.Value);
    }
}

public sealed class ShipOrderHandler(MigrationLog log) : ICommandHandler<ShipOrder> {
    public Task<Unit> HandleAsync(ShipOrder command, CancellationToken cancellationToken) {
        log.FollowUps.Add($"ShipOrder:{command.OrderId}");
        log.ShippedOrders.Add(command.OrderId);

        return Task.FromResult(Unit.Value);
    }
}

public sealed class MigrationLog {
    public List<string> Notifications { get; } = [];

    public List<string> FollowUps { get; } = [];

    public List<string> ShippedOrders { get; } = [];
}

public sealed class OrderPlacedConsumer(TransportMessageReader reader, ICqrsBroker broker) : IMessageTransportHandler {
    public async Task HandleAsync(TransportEnvelope envelope, CancellationToken cancellationToken = default) {
        var message = (OrderPlaced)reader.Deserialize(envelope, typeof(OrderPlaced));
        await broker.PublishAsync(message, cancellationToken).ConfigureAwait(false);
    }
}

/// <summary>
/// CAP-style publisher: CAP's <c>ICapPublisher.Publish</c> maps to the transport publish call with
/// explicit envelope metadata. The message still enters the application through a transport handler.
/// </summary>
public sealed class OrderEventPublisher(IMessageTransport transport) {
    public Task PublishOrderPlacedAsync(string orderId, CancellationToken cancellationToken = default) {
        ArgumentException.ThrowIfNullOrWhiteSpace(orderId);

        return transport.PublishAsync(
            new OrderPlaced(orderId),
            new TransportMessageOptions {
                MessageId = $"order-placed:{orderId}",
                CorrelationId = orderId,
                PartitionKey = orderId,
            },
            cancellationToken);
    }
}

public sealed class OrderSagaState : ISagaState {
    public string CurrentState { get; set; } = string.Empty;

    public string OrderId { get; set; } = string.Empty;

    public string PaymentId { get; set; } = string.Empty;

    public string FailureReason { get; set; } = string.Empty;
}

public enum OrderEvent {
    Placed = 0,
    PaymentTaken = 1,
    PaymentFailed = 2,
    PaymentTimedOut = 3,
}

public sealed class OrderSaga : SagaStateMachine<OrderSagaState, OrderEvent> {
    protected override void Configure() {
        Initially("AwaitingPayment");

        Correlate<OrderPlaced>(OrderEvent.Placed, static message => message.OrderId)
            .Initially()
            .Then(static (state, message) => state.OrderId = message.OrderId)
            .TransitionTo("AwaitingPayment")
            .Compensate("release-stock", static state => new ReleaseStock(state.OrderId))
            .OnTimeout(TimeSpan.FromMinutes(5), static state => new PaymentTimedOut(state.OrderId))
            .Publish(static (state, _) => new ReserveStock(state.OrderId));

        Correlate<PaymentTaken>(OrderEvent.PaymentTaken, static message => message.OrderId)
            .InState("AwaitingPayment")
            .Then(static (state, message) => state.PaymentId = message.PaymentId)
            .TransitionTo("Completed")
            .Completed()
            .Publish(static (state, _) => new ShipOrder(state.OrderId));

        Correlate<PaymentFailed>(OrderEvent.PaymentFailed, static message => message.OrderId)
            .InState("AwaitingPayment")
            .Then(static (state, message) => state.FailureReason = message.Reason)
            .Failure()
            .TransitionTo("Faulted");

        Correlate<PaymentTimedOut>(OrderEvent.PaymentTimedOut, static message => message.OrderId)
            .InState("AwaitingPayment")
            .Failure()
            .TransitionTo("Faulted");
    }
}
