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
    .AddCqrsDeferredDelivery()
    .AddCqrsInMemoryTransport()
    .AddCqrsNotificationOutbox()
    .AddCqrsSagas<OrderSaga>()
    .AddSingleton<MigrationLog>()
    .AddSingleton<IMessageTransportHandler, OrderPlacedConsumer>()
    .AddSingleton<OrderEventPublisher>();

builder.Services.AddTransient(typeof(IPipelineBehavior<,>), typeof(TimingBehavior<,>));

using var host = builder.Build();
await host.StartAsync().ConfigureAwait(false);

var transport = host.Services.GetRequiredService<IMessageTransport>();
await transport.StartAsync().ConfigureAwait(false);

try {
    using var scope = host.Services.CreateScope();
    var broker = scope.ServiceProvider.GetRequiredService<ICqrsBroker>();
    var log = scope.ServiceProvider.GetRequiredService<MigrationLog>();
    var publisher = scope.ServiceProvider.GetRequiredService<OrderEventPublisher>();

    var orderId = await broker.DispatchAsync<PlaceOrder, string>(new PlaceOrder("order-1")).ConfigureAwait(false);
    await broker.PublishAsync(new PaymentTaken(orderId, "payment-1")).ConfigureAwait(false);

    var order = await broker.DispatchAsync<GetOrder, OrderView>(new GetOrder(orderId)).ConfigureAwait(false);

    // A failed payment exercises the declared compensation before the terminal state is written.
    await broker.DispatchAsync<PlaceOrder, string>(new PlaceOrder("order-failed")).ConfigureAwait(false);
    await broker.PublishAsync(new PaymentFailed("order-failed", "card declined")).ConfigureAwait(false);

    // A CAP-style publisher goes through the transport; the registered consumer dispatches locally.
    await publisher.PublishOrderPlacedAsync("order-transport").ConfigureAwait(false);

    await WaitForAsync(
        () => log.FollowUps.Contains("ShipOrder:order-1", StringComparer.Ordinal) &&
              log.FollowUps.Contains("ReserveStock:order-transport", StringComparer.Ordinal) &&
              log.FollowUps.Contains("ReleaseStock:order-failed", StringComparer.Ordinal) &&
              log.Notifications.Contains("order-transport", StringComparer.Ordinal),
        TimeSpan.FromSeconds(5)).ConfigureAwait(false);

    if(!log.Notifications.Contains("order-transport", StringComparer.Ordinal) ||
       !log.FollowUps.Contains("ReserveStock:order-1", StringComparer.Ordinal) ||
       !log.FollowUps.Contains("ShipOrder:order-1", StringComparer.Ordinal) ||
       !log.FollowUps.Contains("ReserveStock:order-transport", StringComparer.Ordinal) ||
       !log.FollowUps.Contains("ReleaseStock:order-failed", StringComparer.Ordinal)) {
        throw new InvalidOperationException(
            "The migration sample did not observe the expected notification, saga, compensation, and transport messages.");
    }

    Console.WriteLine("=== Jeninnet CQRS migration sample ===");
    Console.WriteLine($"command/query: {order.OrderId} -> {order.Status}");
    Console.WriteLine($"notifications: {string.Join(", ", log.Notifications)}");
    Console.WriteLine($"saga follow-ups: {string.Join(", ", log.FollowUps)}");
    Console.WriteLine($"transport dispatch: {log.Notifications.Contains("order-transport", StringComparer.Ordinal)}");
    Console.WriteLine($"compensation: {log.FollowUps.Contains("ReleaseStock:order-failed", StringComparer.Ordinal)}");
}
finally {
    await transport.StopAsync().ConfigureAwait(false);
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
