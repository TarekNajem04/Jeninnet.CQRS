# Migrating from NServiceBus, Rebus, and CAP

This guide maps NServiceBus, Rebus, and CAP concepts to `Jeninnet.CQRS`. It is the second-tier
adoption path after the [MediatR and MassTransit guide](migration-mediatr-masstransit.md). Move one
slice at a time, keep the old stack green, and delete the old registration only after the new path
is verified.

The compiled companion is
[`samples/Jeninnet.CQRS.Sample.Migration`](https://github.com/TarekNajem04/Jeninnet.CQRS/tree/main/samples/Jeninnet.CQRS.Sample.Migration).
Its "after" code covers the shared handler, publisher, saga, compensation, timeout, outbox, deferred
delivery, and test-harness shapes used below. Peer "before" code is illustrative and is not compiled
by this repository; check the current API of the peer version you run.

This is a migration aid, not an automatic source rewriter, and it does not claim feature-for-feature
equivalence. The three peers overlap, but they do not have the same centre of gravity:

| Stack | Primary role | Jeninnet.CQRS equivalent |
|---|---|---|
| NServiceBus | Commercial endpoint framework: transport, handlers, sagas, recoverability, operations tooling | `IMessageTransport`, `IMessageTransportHandler`, `SagaStateMachine<TState,TEvent>`, outbox/inbox, admin dashboard and dead letters |
| Rebus | Lean MIT service bus: transport, handlers, sagas, outbox, timeouts | `IMessageTransport`, `IMessageTransportHandler`, `SagaStateMachine<TState,TEvent>`, outbox/inbox, deferred scheduler |
| CAP | Transactional outbox/inbox event bus with a dashboard | `IMessageTransport`, `IMessageTransportHandler`, notification/command outbox, inbox, admin dashboard |

## Message classification

Before mapping a type, classify the message:

- **Command**: one owner, may change state, may return a result. Use `ICommand<TResult>` or `ICommand`.
- **Query**: one handler, read-only intent. Use `IQuery<TResult>` or `IStreamQuery<TItem>`.
- **Notification**: local fan-out to every handler. Use `INotification`.
- **Transport message**: a broker envelope whose payload is deserialized into one of the above. The
  transport delivers it; the application decides whether it becomes a command or a notification.

NServiceBus and Rebus handlers combine transport receipt and application work in one class. CAP
subscribers bind a topic to a method. `Jeninnet.CQRS` keeps the transport adapter and the
application handler separate: the adapter deserializes the envelope and dispatches the application
contract. That extra type is the seam that keeps the broker replaceable.

## NServiceBus mapping

NServiceBus is an endpoint framework. `Jeninnet.CQRS` uses the generic host and explicit packages
instead of one endpoint configuration object.

| NServiceBus | Jeninnet.CQRS | Migration note |
|---|---|---|
| `EndpointConfiguration` + `Endpoint.Start` | `IHost` + `AddCqrs()` + a transport extension | The host owns startup, lifetime, health, and DI. |
| `IMessageSession` / `IEndpointInstance` | `IMessageTransport` for broker work; `ICqrsBroker` for in-process work | Do not use one façade for both. |
| `Send` | `IMessageTransport.SendAsync` | Point-to-point delivery uses the configured queue/topic. |
| `Publish` (broker event) | `IMessageTransport.PublishAsync` | Broker fan-out; subscriptions live in transport topology. |
| `Subscribe<T>` | transport topology / provider configuration | There is no generic runtime subscription façade. |
| `SendLocal` | `ICqrsBroker.DispatchAsync` or `ICqrsBroker.PublishAsync` | Local dispatch stays in process. |
| `IHandleMessages<T>` | `IMessageTransportHandler` adapter + `ICommandHandler<T>` or `INotificationHandler<T>` | The adapter deserializes; the application handler owns business logic. |
| `IMessageHandlerContext` | `TransportEnvelope` + scoped DI | Envelope metadata and the scoped service provider replace the handler context. |
| Message conventions (`DefiningCommandsAs`, etc.) | explicit `ICommand` / `INotification` contracts | No convention-based message discovery. |
| `Saga<TData>` | `SagaStateMachine<TState,TEvent>` | State is an explicit table; no convention discovery. |
| `IAmStartedByMessages<T>` | `Correlate<T>(...).Initially()` | The starting event creates the row. |
| `IHandleMessages<T>` in a saga | `Correlate<T>(...).InState(...)` | The source state is explicit. |
| `ConfigureHowToFindSaga` + `MapSaga` | `Correlate<T>(eventId, message => correlationId)` | Correlation is a function per message type. |
| `RequestTimeout` / `IHandleTimeouts<T>` | `OnTimeout` or `Schedule` on a transition | Requires `AddCqrsDeferredDelivery()` or a durable deferred store. |
| `Complete()` / `MarkAsComplete()` | `Completed()` on a transition with a terminal target | Terminal states are declared, not inferred. |
| `EnableOutbox()` | `AddCqrsNotificationOutbox()` or `AddCqrsEfNotificationOutbox(...)` | At-least-once delivery; use the inbox for duplicates. |
| NServiceBus inbox / idempotency | `AddCqrsInbox()` / `AddCqrsEfInbox(...)` or idempotency behavior | Deduplicate by broker message id or a business key. |
| `Recoverability` immediate/delayed retries | provider retry policy + `IDeadLetterStore` | Retry policy stays with the transport; poison messages are visible. |
| Error queue / audit queue | `IDeadLetterStore`, dead-letter CLI, admin dashboard | No ServiceControl ingestion protocol; the store is the audit seam. |
| `NServiceBus.Testing` | `AddCqrsTestHarness()` / `SagaTestHarness<TState,TEvent>` | In-process assertions; keep provider-backed integration tests. |
| `SendOptions` / `AttachHeader` | `TransportMessageOptions` / `TransportEnvelope.Headers` | Headers are transport-neutral strings. |
| `UseSerialization<T>` | serializer package (`AddCqrsMessageSerialization`, JSON/MessagePack/Newtonsoft) | One serializer per process. |
| `UsePersistence<T>` | EF Core store package for the specific capability | Pick the store per capability, not one endpoint persistence. |
| `IWantToRunWhenEndpointStartsAndStops` | `IHostedService` | Standard host lifetime. |
| NServiceBus licence | MIT `Jeninnet.CQRS` packages | See [licensing](#nservicebus-licensing). |

### Endpoint and message session

Before (illustrative NServiceBus code; the package is not referenced by this repository):

```csharp
var endpointConfiguration = new EndpointConfiguration("Orders");
endpointConfiguration.UseTransport(new RabbitMQTransport(...));
endpointConfiguration.UsePersistence<SqlPersistence>();
endpointConfiguration.EnableOutbox();

var endpoint = await Endpoint.Start(endpointConfiguration);
await endpoint.Publish(new OrderPlaced(orderId));
```

After (compiled registration shape in the migration sample):

```csharp
var builder = Host.CreateApplicationBuilder(args);

builder.Services
    .AddCqrs()
    .AddCqrsMessageSerialization()
    .AddCqrsRabbitMq(rabbit => {
        rabbit.HostName = "rabbitmq";
        rabbit.UserName = Environment.GetEnvironmentVariable("RABBITMQ_USER")!;
        rabbit.Password = Environment.GetEnvironmentVariable("RABBITMQ_PASSWORD")!;
    });

using var host = builder.Build();
await host.StartAsync(cancellationToken);

var transport = host.Services.GetRequiredService<IMessageTransport>();
await transport.PublishAsync(
    new OrderPlaced(orderId),
    new TransportMessageOptions { MessageId = $"order-placed:{orderId}" },
    cancellationToken);
```

The transport extension registers a hosted service, so the host starts and stops the transport.
Resolve the transport only after the host starts. Use `SendAsync` for a command and `PublishAsync`
for a broker event.

### Handlers

Before (illustrative NServiceBus code):

```csharp
public sealed class OrderPlacedHandler : IHandleMessages<OrderPlaced> {
    public Task Handle(OrderPlaced message, IMessageHandlerContext context) =>
        context.Send(new ReserveStock(message.OrderId));
}
```

After (compiled in the migration sample):

```csharp
public sealed class OrderPlacedConsumer(TransportMessageReader reader, ICqrsBroker broker)
    : IMessageTransportHandler {
    public async Task HandleAsync(
        TransportEnvelope envelope,
        CancellationToken cancellationToken = default) {
        var message = (OrderPlaced)reader.Deserialize(envelope, typeof(OrderPlaced));
        await broker.PublishAsync(message, cancellationToken).ConfigureAwait(false);
    }
}

builder.Services.AddSingleton<IMessageTransportHandler, OrderPlacedConsumer>();
```

If the envelope payload is a command, inject `ICommandDispatcher` and call `DispatchAsync` instead
of publishing a notification. Keep the adapter small: deserialize, validate envelope concerns
(tenant, schema version, headers), then dispatch. Add inbox/idempotency when the broker delivers
at-least-once.

### Sagas, timeouts, and compensation

Before (illustrative NServiceBus code):

```csharp
public sealed class OrderSaga : Saga<OrderSagaData>,
    IAmStartedByMessages<OrderPlaced>,
    IHandleMessages<PaymentTaken>,
    IHandleTimeouts<PaymentTimeout> {
    protected override void ConfigureHowToFindSaga(SagaPropertyMapper<OrderSagaData> mapper) {
        mapper.MapSaga(saga => saga.OrderId)
            .ToMessage<OrderPlaced>(message => message.OrderId)
            .ToMessage<PaymentTaken>(message => message.OrderId);
    }

    public Task Handle(OrderPlaced message, IMessageHandlerContext context) {
        Data.OrderId = message.OrderId;

        return RequestTimeout<PaymentTimeout>(context, TimeSpan.FromMinutes(5));
    }

    public Task Handle(PaymentTaken message, IMessageHandlerContext context) {
        Data.PaymentId = message.PaymentId;
        MarkAsComplete();

        return Task.CompletedTask;
    }

    public Task Timeout(PaymentTimeout state, IMessageHandlerContext context) {
        MarkAsComplete();

        return Task.CompletedTask;
    }
}
```

After (compiled in the migration sample):

```csharp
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
    }
}

builder.Services
    .AddCqrsDeferredDelivery()
    .AddCqrsSagas<OrderSaga>();
```

`Compensate` records an undo step for the transition that performed the work. A transition marked
`Failure()` runs the completed steps in reverse before the terminal state is written. `OnTimeout`
schedules a timeout event through the deferred scheduler; if the saga already left the waiting
state, the timeout has no matching transition and is ignored. Declare timeouts and compensations
explicitly rather than relying on hidden conventions.

### Hosting and startup

Before (illustrative NServiceBus code):

```csharp
public sealed class Startup : IWantToRunWhenEndpointStartsAndStops {
    public Task Start(CancellationToken cancellationToken) => Task.CompletedTask;

    public Task Stop(CancellationToken cancellationToken) => Task.CompletedTask;
}
```

After (standard generic-host lifetime):

```csharp
public sealed class StartupHostedService : IHostedService {
    public Task StartAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}

builder.Services.AddHostedService<StartupHostedService>();
```

The generic host owns startup, shutdown, and cancellation. Keep endpoint subscription or topology
setup in the transport package and keep application warm-up in an `IHostedService`. A legacy
`IAmAStartup` contract maps to the same seam.

### Outbox, inbox, and recovery

Before (illustrative NServiceBus code):

```csharp
endpointConfiguration.EnableOutbox();
endpointConfiguration.Recoverability()
    .Immediate(retry => retry.NumberOfRetries(3))
    .Delayed(delayed => delayed.NumberOfRetries(2));
```

After (durable variant; the in-memory registration is compiled in the migration sample):

```csharp
builder.Services
    .AddCqrsTransactionBehavior()
    .AddCqrsEfNotificationOutbox(options => options.UseSqlServer(connectionString))
    .AddCqrsEfInbox(options => options.UseSqlServer(connectionString));
```

- The notification outbox stages notifications next to the business transaction and delivers them
  at-least-once. `AddCqrsOutboxRelay<TTransport>()` hands broker delivery to the relay.
- The transactional command outbox is the command-side equivalent for void commands. It is not a
  synchronous request/reply surface.
- The inbox records processed broker message ids. Keep handlers idempotent anyway: a crash between
  the side effect and inbox completion is still possible.
- Recoverability maps to the selected transport's retry policy and dead-letter configuration. Use
  `jeninnet-cqrs dead-letter` or the admin dashboard to inspect and replay poison messages.
- NServiceBus audit/error queues do not have a wire-compatible ServiceControl equivalent here. The
  dead-letter store, dashboard, diagnostics, and saga timeline are the operational surfaces.

### Testing and operations

Before (illustrative NServiceBus testing code):

```csharp
var context = new TestableMessageHandlerContext();
await new OrderPlacedHandler().Handle(new OrderPlaced("order-1"), context);
context.SentMessages.Single().Message.Should().BeOfType<ReserveStock>();
```

After (compiled in the migration sample):

```csharp
var services = new ServiceCollection();
services
    .AddCqrs()
    .AddCqrsMessageSerialization()
    .AddCqrsNotifications()
    .AddCqrsTestHarness()
    .AddSingleton<MigrationLog>();

await using var harness = await services.BuildCqrsTestHostAsync();
var orderId = await harness.InvokeAndWaitAsync<PlaceOrder, string>(new PlaceOrder("harness-1"));

harness.Consumed.Single<PlaceOrder>();
harness.Published.Single<OrderPlaced>();
```

The harness records consumed commands/queries, published notifications, transport sends, scheduled
messages, and saga observations. It is an in-process test double; keep provider-backed integration
tests for broker delivery, retries, and store behavior. For sagas use
`SagaTestHarness<TState,TEvent>` or `host.CreateSagaHarness<TState,TEvent>(machine)`.

### NServiceBus licensing

NServiceBus is a commercially licensed product. Confirm the current licence terms, editions, and
non-production allowances with Particular before planning a cutover. Rebus and CAP are MIT-licensed,
and `Jeninnet.CQRS` is MIT-licensed with no runtime key. Do not copy peer source or configuration
into this repository; re-implement the mapped behaviour against the documented contracts.

## Rebus mapping

Rebus is the closest small-team peer: lean, MIT, with handlers, sagas, outbox, and timeouts. The
mapping is mostly a package and lifecycle split.

| Rebus | Jeninnet.CQRS | Migration note |
|---|---|---|
| `Configure.With(...)` / `AddRebus(...)` | `IHost` + `AddCqrs()` + a transport extension | One host owns transport, DI, and lifetime. |
| `IBus` | `IMessageTransport` for broker work; `ICqrsBroker` for in-process work | Split the two concerns. |
| `Send` / `Publish` | `IMessageTransport.SendAsync` / `PublishAsync` | Topology and subscriptions are provider configuration. |
| `Subscribe<T>` | transport topology / provider configuration | No generic runtime subscription façade. |
| `Defer` | `IMessageScheduler.ScheduleAsync` or a saga `Schedule`/`OnTimeout` | Requires a scheduler or deferred store. |
| `IHandleMessages<T>` | `IMessageTransportHandler` adapter + application handler | The adapter deserializes and dispatches. |
| `MessageContext.Current` | `TransportEnvelope` + scoped DI | Headers and correlation are on the envelope. |
| `Saga<TData>` | `SagaStateMachine<TState,TEvent>` | Explicit state table and transitions. |
| `IAmInitiatedBy<T>` | `Correlate<T>(...).Initially()` | The initiating event creates the row. |
| `IHandleMessages<T>` in a saga | `Correlate<T>(...).InState(...)` | The source state is explicit. |
| `CorrelateMessages` | `Correlate<T>(eventId, message => correlationId)` | Correlation is per message type. |
| `RequestTimeout` / deferred self-messages | `OnTimeout` / `Schedule` on a transition | Use `AddCqrsDeferredDelivery()` or the durable variant. |
| `MarkAsComplete()` | `Completed()` with a terminal target | Terminal states are declared. |
| Rebus outbox (`Outbox(...)`) | `AddCqrsNotificationOutbox()` / command outbox + inbox | At-least-once; deduplicate incoming work. |
| `Rebus.Persistence.*` | EF Core store package for the capability | Sagas, outbox, inbox, scheduler, and idempotency are separate stores. |
| `Options.RetryStrategy` / error queue | provider retry policy + `IDeadLetterStore` | Keep retry policy in the transport package. |
| `Rebus.TestHelpers` (`FakeBus`, `SagaFixture`) | `AddCqrsTestHarness()` / `SagaTestHarness<TState,TEvent>` | Assert recorded messages and state transitions. |
| `Rebus.ServiceProvider` / handler activator | `AddCqrs()` source-generated registration | Register handlers in other assemblies explicitly or use the reflection fallback during migration. |
| Rebus transport packages (`Rebus.RabbitMq`, `Rebus.Kafka`, ...) | the matching `Jeninnet.CQRS.Transport.*` package | One transport per service. |
| Rebus licence | MIT `Jeninnet.CQRS` packages | No runtime key. |

### Bus configuration and handlers

Before (illustrative Rebus code):

```csharp
services.AddRebus(configure => configure
    .Transport(t => t.UseRabbitMq(connectionString, "orders"))
    .Outbox(o => o.StoreInSqlServer(connectionString, "Outbox"))
    .Sagas(s => s.StoreInSqlServer(connectionString, "Sagas", "SagaIndex")));

public sealed class OrderPlacedHandler(IBus bus) : IHandleMessages<OrderPlaced> {
    public Task Handle(OrderPlaced message) =>
        bus.Send(new ReserveStock(message.OrderId));
}
```

After (compiled registration shape in the migration sample):

```csharp
builder.Services
    .AddCqrs()
    .AddCqrsMessageSerialization()
    .AddCqrsInMemoryTransport();

builder.Services.AddSingleton<IMessageTransportHandler, OrderPlacedConsumer>();
```

`AddCqrsInMemoryTransport()` is for local development and tests. In production, replace it with
`AddCqrsRabbitMq(...)`, `AddCqrsKafka(...)`, or another provider extension. The handler adapter and
application contracts do not change when the transport changes.

### Sagas and deferred work

Before (illustrative Rebus code):

```csharp
public sealed class OrderSaga(IBus bus) : Saga<OrderSagaData>,
    IAmInitiatedBy<OrderPlaced>,
    IHandleMessages<PaymentTaken> {
    protected override void CorrelateMessages(ICorrelationConfig<OrderSagaData> config) {
        config.Correlate<OrderPlaced>(message => message.OrderId, data => data.OrderId);
        config.Correlate<PaymentTaken>(message => message.OrderId, data => data.OrderId);
    }

    public async Task Handle(OrderPlaced message) {
        Data.OrderId = message.OrderId;
        await bus.Defer(TimeSpan.FromMinutes(5), new PaymentTimeout(message.OrderId));
        await bus.Send(new ReserveStock(message.OrderId));
    }

    public Task Handle(PaymentTaken message) {
        MarkAsComplete();

        return Task.CompletedTask;
    }
}
```

After: use the same `SagaStateMachine<TState,TEvent>` shown in the
[NServiceBus saga section](#sagas-timeouts-and-compensation). `Defer` maps to `OnTimeout` or
`Schedule` on the transition; `MarkAsComplete` maps to `Completed()` with a terminal target.

For non-saga deferred work, inject `IMessageScheduler` and call `ScheduleAsync`/`ScheduleAtAsync`.
For durable scheduling, register the EF scheduler and leader election; see
[Deferred and scheduled delivery](deferred-scheduling.md).

### Outbox and persistence

Before (illustrative Rebus code):

```csharp
services.AddRebus(configure => configure
    .Transport(t => t.UseRabbitMq(connectionString, "orders"))
    .Outbox(o => o.StoreInSqlServer(connectionString, "Outbox")));
```

After (durable variant; the in-memory notification outbox is compiled in the migration sample):

```csharp
builder.Services
    .AddCqrsTransactionBehavior()
    .AddCqrsEfNotificationOutbox(options => options.UseSqlServer(connectionString))
    .AddCqrsEfInbox(options => options.UseSqlServer(connectionString));
```

Rebus persistence packages map to the EF Core store for the specific capability:
`AddCqrsEfSagas<TSaga>()`, `AddCqrsEfNotificationOutbox(...)`, `AddCqrsEfInbox(...)`,
`AddCqrsEfDeferredDelivery(...)`, and `AddCqrsEfScheduler(...)`. There is no single endpoint
persistence switch; compose only the stores the service needs.

### Testing and operations

Before (illustrative Rebus test-helper code):

```csharp
using var fixture = SagaFixture.For(() => new OrderSaga(bus));
fixture.Deliver(new OrderPlaced("order-1"));
fixture.Data.Single<OrderSagaData>().OrderId.Should().Be("order-1");
```

After:

```csharp
using var harness = new SagaTestHarness<OrderSagaState, OrderPlaced>(new OrderSaga());

var created = await harness.When(new OrderPlaced("order-1"));
created.ShouldHaveTransitionedTo("AwaitingPayment");
created.ShouldHavePublished<ReserveStock>();
```

`SagaTestHarness<TState,TEvent>` exercises correlation, transitions, and follow-ups without a host.
For the full pipeline, use `AddCqrsTestHarness()` and keep provider integration tests for broker and
store semantics. Rebus's dashboard/error queue is replaced by the admin dashboard, dead-letter
store, diagnostics, and saga timeline described in the [operations guide](operations.md).

## CAP mapping

CAP is an outbox/inbox event bus with a dashboard, not a mediator or a saga engine. Its strengths
are transactional consistency and a small operational story. The mapping therefore concentrates on
publish/subscribe, transaction boundaries, idempotency, and operations.

| CAP | Jeninnet.CQRS | Migration note |
|---|---|---|
| `AddCap(...)` | `AddCqrs()` + a transport extension + outbox/inbox registration | CAP bundles transport and outbox; here they are explicit. |
| `ICapPublisher` | `IMessageTransport` for broker work; `ICqrsBroker` for local work | Do not use a broker publisher for local notifications. |
| `Publish` / `PublishAsync` | `IMessageTransport.PublishAsync` | Provide `TransportMessageOptions` for id, correlation, and partition key. |
| `PublishDelayAsync` | `IMessageScheduler.ScheduleAsync` | Requires a scheduler; saga timeouts use `OnTimeout`. |
| `[CapSubscribe("topic")]` | `IMessageTransportHandler` + application handler | Topic mapping belongs in the transport adapter/topology. |
| `ICapSubscribe` | `IMessageTransportHandler` registration | No attribute scanning; register handlers explicitly. |
| CAP topic name | `TransportTopology` / naming convention | The provider resolves exchange/queue/topic names. |
| `CapOptions` transport settings | `AddCqrs<Provider>(options => ...)` | Topology, credentials, and retry stay provider-specific. |
| CAP transaction integration (`BeginTransaction(_capBus)`) | `AddCqrsTransactionBehavior()` + notification/command outbox | At-least-once, not a distributed transaction. |
| CAP outbox/inbox tables | `AddCqrsEfNotificationOutbox(...)` / `AddCqrsEfInbox(...)` | Separate stores; no shared CAP table contract. |
| CAP duplicate delivery | inbox/idempotency behavior + idempotent handlers | Delivery is at-least-once. |
| CAP dashboard (`UseDashboard`) | `AddCqrsAdminDashboard()` + `MapCqrsAdminDashboard()` | Read-only operations views plus opt-in saga actions. |
| CAP subscribe filters (`SubscribeFilter`) | `IReceiveFilter<TMessage>` / `AddReceiveFilter<TMessage,TFilter>()` | Filters are per message type/endpoint, not per topic method. |
| CAP publish filters | pipeline behaviors / transport observers | Choose the seam by whether the concern is application or transport. |
| CAP retry (`FailedRetryCount`) | provider retry policy + dead-letter store | Same failure path as the other transports. |
| CAP storage packages | EF Core store package for the capability | Schema and migrations are application-owned. |
| CAP sagas | `SagaStateMachine<TState,TEvent>` | CAP has no saga engine; add the Sagas package when workflow needs it. |
| CAP testing | `AddCqrsTestHarness()` | In-process assertions; keep provider tests. |
| CAP licence | MIT `Jeninnet.CQRS` packages | No runtime key. |

### Publish and transaction boundaries

Before (illustrative CAP code):

```csharp
public sealed class OrderService(ICapPublisher publisher, OrderDbContext dbContext) {
    public async Task PlaceAsync(Order order, CancellationToken cancellationToken) {
        using var transaction = dbContext.Database.BeginTransaction(publisher, autoCommit: false);

        dbContext.Orders.Add(order);
        await publisher.PublishAsync("orders.placed", new OrderPlaced(order.Id), cancellationToken);
        await dbContext.SaveChangesAsync(cancellationToken);
        transaction.Commit();
    }
}
```

After (compiled publisher shape in the migration sample):

```csharp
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
```

To keep the business write and the outgoing notification consistent, wrap the command in
`AddCqrsTransactionBehavior()` and use the notification outbox (or the command outbox for a void
command). The outbox is at-least-once. It is not a distributed transaction protocol and it does not
turn CAP's broker write into exactly-once delivery.

### Subscribe and filters

Before (illustrative CAP code):

```csharp
public sealed class OrderPlacedSubscriber : ICapSubscribe {
    [CapSubscribe("orders.placed")]
    public Task HandleAsync(OrderPlaced message, CancellationToken cancellationToken) =>
        Task.CompletedTask;
}
```

After (compiled in the migration sample):

```csharp
public sealed class OrderPlacedConsumer(TransportMessageReader reader, ICqrsBroker broker)
    : IMessageTransportHandler {
    public async Task HandleAsync(
        TransportEnvelope envelope,
        CancellationToken cancellationToken = default) {
        var message = (OrderPlaced)reader.Deserialize(envelope, typeof(OrderPlaced));
        await broker.PublishAsync(message, cancellationToken).ConfigureAwait(false);
    }
}

builder.Services.AddSingleton<IMessageTransportHandler, OrderPlacedConsumer>();
```

CAP's `[CapSubscribe]` method is both the subscription and the handler. Here the transport handler
owns the subscription, and the application handler owns the work. Map a CAP topic to the message
type in the adapter or in the provider topology; do not let topic strings leak into domain handlers.

For cross-cutting receive concerns use `AddReceiveFilter<TMessage,TFilter>()`; for application
concerns use a pipeline behavior. CAP filters can run before/after/exception around a subscriber
method, while `IReceiveFilter<T>` runs around transport delivery.

### Outbox, idempotency, and dashboard

Before (illustrative CAP registration):

```csharp
services.AddCap(options => {
    options.UseEntityFramework<OrderDbContext>();
    options.UseRabbitMQ(connectionString);
    options.UseDashboard();
});
```

After (durable variant; the in-memory notification outbox is compiled in the migration sample):

```csharp
builder.Services
    .AddCqrsTransactionBehavior()
    .AddCqrsEfNotificationOutbox(options => options.UseSqlServer(connectionString))
    .AddCqrsEfInbox(options => options.UseSqlServer(connectionString))
    .AddCqrsRabbitMq(rabbit => rabbit.HostName = "rabbitmq");

builder.Services
    .AddCqrsAdminDashboard()
    .AddAuthorization();
```

The dashboard and API are read-only by default; saga actions are opt-in through
`CqrsAdminOptions.EnableSagaActions`, authorization, and antiforgery. See
[Operations dashboard and runbooks](operations.md) and the
[read-only dashboard safety rules](operations.md#read-only-dashboard).

### Sagas and testing

CAP has no saga engine. When the workflow needs durable state, correlation, timeouts, or
compensation, add `Jeninnet.CQRS.Sagas` and model it as a `SagaStateMachine<TState,TEvent>`. Do not
emulate a saga with a chain of independent CAP subscribers: a subscriber cannot provide the
transition table, terminal-state guard, or reverse compensation.

CAP's testing story is an in-process host with recorded messages. Use
`AddCqrsTestHarness()` for handler and notification assertions, and keep broker-backed integration
tests for the CAP transport path you are leaving behind. The harness does not prove broker
delivery, ordering, or deduplication.

## Migration analyzer

`Jeninnet.CQRS.Analyzers` detects the peer contracts below without referencing NServiceBus, Rebus,
or CAP. The diagnostics are `Info` by default and link back to the relevant section of this guide.

| ID | Detects | Suggested action | Code fix |
|---|---|---|---|
| `CQRS0014` | NServiceBus `IHandleMessages<T>`, `IHandleTimeouts<T>`, `IAmStartedByMessages<T>` | Split into `IMessageTransportHandler` plus application dispatch; sagas use `SagaStateMachine<TState,TEvent>` | Review-only |
| `CQRS0015` | NServiceBus `Saga<TData>` and `AddSaga<T>` registration | Rebuild as a `SagaStateMachine<TState,TEvent>` transition table | Review-only |
| `CQRS0016` | NServiceBus `IWantToRunWhenEndpointStartsAndStops` and legacy `IAmAStartup` | Move start/stop work to `IHostedService` | Review-only |
| `CQRS0017` | NServiceBus `EnableOutbox` registration | Review notification/command outbox, relay, and inbox semantics | Review-only |
| `CQRS0018` | Rebus `IHandleMessages<T>` (including `Rebus.Handlers`) | Split into `IMessageTransportHandler` plus application dispatch | Review-only |
| `CQRS0019` | Rebus `Saga<TData>`, `IAmInitiatedBy<T>`, and `.Sagas(...)` registration | Rebuild as a `SagaStateMachine<TState,TEvent>` transition table | Review-only |
| `CQRS0020` | Rebus `.Outbox(...)` registration | Review notification/command outbox and inbox semantics | Review-only |
| `CQRS0021` | CAP `ICapSubscribe` and `[CapSubscribe]` | Move topic binding to `IMessageTransportHandler` plus application dispatch | Review-only |
| `CQRS0022` | CAP `AddCap` registration | Review transaction behavior, outbox/inbox, and the admin dashboard | Review-only |

Every second-tier diagnostic is review-only: replacing a peer handler changes the transport adapter,
saga state, startup lifetime, or subscriber plumbing, so a mechanical rewrite would not compile or
would silently change semantics. Raise or suppress a rule per project:

```ini
[*.cs]
dotnet_diagnostic.CQRS0014.severity = warning
```

See [Jeninnet.CQRS.Analyzers](../packages/jeninnet-cqrs-analyzers.md) for the package and the
[MediatR and MassTransit migration guide](migration-mediatr-masstransit.md#migration-analyzer) for
the first-tier diagnostics.

## Compatibility checklist

- [ ] **Licensing:** confirm NServiceBus seats, editions, and non-production terms with Particular;
      Rebus and CAP are MIT; `Jeninnet.CQRS` is MIT with no runtime key.
- [ ] **Transport:** choose one `Jeninnet.CQRS.Transport.*` package per service and remove the peer
      bus package from that service. Do not run two buses around the same handler.
- [ ] **Contracts:** classify each peer message as command, query, notification, or transport
      message; rename it to `ICommand`, `IQuery`, `INotification`, or a plain payload.
- [ ] **Handlers:** split each peer handler into `IMessageTransportHandler` (deserialize and
      dispatch) and an application `ICommandHandler`/`INotificationHandler`.
- [ ] **Sagas:** rebuild saga state as `ISagaState`; map every message with `Correlate`, declare
      `Initially`/`InState`, and make terminal states, timeouts, and compensations explicit.
- [ ] **Outbox/inbox:** replace the peer outbox with the notification outbox (or command outbox) and
      the inbox/idempotency store. Keep handlers idempotent; delivery is at-least-once.
- [ ] **Testing:** replace `NServiceBus.Testing`, `Rebus.TestHelpers`, or CAP test hosts with
      `AddCqrsTestHarness()`/`SagaTestHarness`; keep provider integration tests.
- [ ] **Analyzer:** enable `Jeninnet.CQRS.Analyzers` and review `CQRS0014`–`CQRS0022`; the
      second-tier diagnostics are review-only and never rewrite peer code automatically.
- [ ] **Headers:** move correlation, causation, tenant, partition, and custom headers into
      `TransportMessageOptions`/`TransportEnvelope.Headers`.
- [ ] **Operations:** map error/audit queues, dashboards, and retry policies to the dead-letter
      store, admin dashboard, diagnostics, health checks, and transport retry policy.
- [ ] **AOT/trimming:** if the service publishes natively, verify the selected transport and stores
      against the [AOT and trimming matrix](aot.md); generated registration is the supported path.
- [ ] **Cutover:** run the compiled sample, the new service tests, and a production-like broker test
      before deleting the old endpoint, subscriptions, and peer packages.

## Staged migration

1. **In-process first.** Move commands, queries, and notifications behind `ICqrsBroker` while the
   peer endpoint still owns its remaining slices. Keep contracts separate so both stacks can run.
2. **Durability next.** Add the outbox, inbox/idempotency, and durable saga store for slices that
   need restart safety. Confirm the failure path, not only the happy path.
3. **Transport next.** Move one endpoint or topic at a time to `IMessageTransportHandler`; keep the
   old bus consuming the same broker until the new handler is verified.
4. **Remove the peer.** Delete the old endpoint configuration, subscriptions, handlers, test
   helpers, and packages only after the new paths are green in production-like tests.

## AOT and trimming

`AddCqrs()` is source-generated and is the AOT-friendly registration path. `AddCqrsByReflection()`
uses runtime assembly scanning and is not part of the AOT claim. Transport SDKs, OpenAPI, ASP.NET
Core validation filters, EF Core stores, and the admin dashboard have their own trimming guidance;
see [AOT and trimming](aot.md) before publishing natively. CAP/NServiceBus/Rebus packages are not
referenced by the compiled sample, so no peer SDK enters the trimmed application.

## Limits

- There is no automatic code rewriter and no peer-package importer; this guide is a mapping.
- Peer APIs drift. The "before" snippets are illustrative; compile the peer-side examples against
  the exact version you run before relying on them.
- The notification outbox is not a general distributed transaction. CAP's transaction integration
  and NServiceBus/Rebus outboxes use different storage and recovery mechanisms; do not assume
  identical guarantees.
- The admin dashboard is not ServiceControl/ServicePulse, and the dead-letter store is not an error
  queue ingestion protocol. It is a read-only operations surface plus controlled replay.
- The in-memory test harness proves application flow, not broker delivery, ordering, or
  deduplication guarantees.
- Licensing is a planning constraint, not only a package swap. Confirm NServiceBus terms before a
  cutover; Rebus and CAP do not remove the need to review their transport/provider licences.

## Compiled companion and next reading

- [Migration sample](https://github.com/TarekNajem04/Jeninnet.CQRS/tree/main/samples/Jeninnet.CQRS.Sample.Migration)
- [MediatR and MassTransit migration guide](migration-mediatr-masstransit.md)
- [Getting started](getting-started.md)
- [Concepts](concepts.md)
- [Transports](transports.md)
- [Outbox and inbox](outbox-inbox.md)
- [Deferred and scheduled delivery](deferred-scheduling.md)
- [Sagas](sagas.md)
- [Testing](testing.md)
- [Operations dashboard and runbooks](operations.md)
- [AOT and trimming](aot.md)
- [Jeninnet.CQRS.Analyzers](../packages/jeninnet-cqrs-analyzers.md)
- [Jeninnet.CQRS.Testing](../packages/jeninnet-cqrs-testing.md)
- [Jeninnet.CQRS.Sagas](../packages/jeninnet-cqrs-sagas.md)
- [Jeninnet.CQRS.Idempotency.EntityFrameworkCore](../packages/jeninnet-cqrs-idempotency-entityframeworkcore.md)
