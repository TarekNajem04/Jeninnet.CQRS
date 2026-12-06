//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//
var builder = Host.CreateApplicationBuilder(args);

builder.Services
    .AddCqrs()
    .AddCqrsMessageSerialization()
    .AddCqrsNotificationOutbox()
    .AddCqrsSagas<OrderSaga>()
    .AddSingleton<MigrationLog>()
    .AddSingleton<IMessageTransportHandler, OrderPlacedConsumer>();

builder.Services.AddTransient(typeof(IPipelineBehavior<,>), typeof(TimingBehavior<,>));

using var host = builder.Build();
await host.StartAsync().ConfigureAwait(false);

try {
    var broker = host.Services.GetRequiredService<ICqrsBroker>();
    var log = host.Services.GetRequiredService<MigrationLog>();

    var orderId = await broker.DispatchAsync<PlaceOrder, string>(new PlaceOrder("order-1")).ConfigureAwait(false);
    await broker.PublishAsync(new PaymentTaken(orderId, "payment-1")).ConfigureAwait(false);

    var order = await broker.DispatchAsync<GetOrder, OrderView>(new GetOrder(orderId)).ConfigureAwait(false);

    var consumer = host.Services.GetRequiredService<IMessageTransportHandler>();
    var serializer = host.Services.GetRequiredService<IMessageSerializer>();
    var payload = serializer.Serialize(new OrderPlaced("order-2"), typeof(OrderPlaced));
    var envelope = new TransportEnvelope(
        "migration-order-2",
        typeof(OrderPlaced).AssemblyQualifiedName!,
        serializer.ContentType,
        payload,
        CorrelationId: "migration-correlation",
        CausationId: null,
        TenantId: null,
        PartitionKey: null,
        DateTimeOffset.UtcNow,
        new Dictionary<string, string>(StringComparer.Ordinal),
        new TransportTopology("orders", "orders", "orders", "orders"),
        TransportDeliveryMode.Publish);

    await consumer.HandleAsync(envelope).ConfigureAwait(false);
    await WaitForAsync(
        () => log.FollowUps.Count >= 3 && log.Notifications.Count >= 2,
        TimeSpan.FromSeconds(5)).ConfigureAwait(false);

    if(!log.Notifications.Contains("order-2", StringComparer.Ordinal) ||
       !log.FollowUps.Contains("ReserveStock:order-1", StringComparer.Ordinal) ||
       !log.FollowUps.Contains("ShipOrder:order-1", StringComparer.Ordinal) ||
       !log.FollowUps.Contains("ReserveStock:order-2", StringComparer.Ordinal)) {
        throw new InvalidOperationException(
            "The migration sample did not observe the expected notification and saga follow-up messages.");
    }

    Console.WriteLine("=== Jeninnet CQRS migration sample ===");
    Console.WriteLine($"command/query: {order.OrderId} -> {order.Status}");
    Console.WriteLine($"notifications: {string.Join(", ", log.Notifications)}");
    Console.WriteLine($"saga follow-ups: {string.Join(", ", log.FollowUps)}");
    Console.WriteLine($"consumer dispatch: {log.Notifications.Contains("order-2", StringComparer.Ordinal)}");
}
finally {
    await host.StopAsync().ConfigureAwait(false);
}

var harnessServices = new ServiceCollection();
harnessServices
    .AddCqrs()
    .AddCqrsMessageSerialization()
    .AddCqrsNotifications()
    .AddCqrsTestHarness()
    .AddSingleton<MigrationLog>();

await using var harness = await harnessServices.BuildCqrsTestHostAsync().ConfigureAwait(false);
var harnessOrderId = await harness.InvokeAndWaitAsync<PlaceOrder, string>(new PlaceOrder("harness-1")).ConfigureAwait(false);
harness.Consumed.Single<PlaceOrder>();
harness.Published.Single<OrderPlaced>();

Console.WriteLine($"test harness: {harnessOrderId} -> {harness.Published.Single<OrderPlaced>().OrderId}");
Console.WriteLine("=== Migration sample complete ===");

static async Task WaitForAsync(Func<bool> condition, TimeSpan timeout) {
    var deadline = DateTimeOffset.UtcNow.Add(timeout);

    while(!condition() && DateTimeOffset.UtcNow < deadline) {
        await Task.Delay(TimeSpan.FromMilliseconds(25)).ConfigureAwait(false);
    }
}
