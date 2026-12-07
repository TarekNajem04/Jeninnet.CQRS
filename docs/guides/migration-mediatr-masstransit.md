# Migrating from MediatR and MassTransit

This guide maps MediatR and MassTransit concepts to `Jeninnet.CQRS`. It is a migration aid, not an
automatic source rewriter: move one slice at a time, keep the old stack green, and delete the old
registration only after the new path is verified.

The compiled companion is
[`samples/Jeninnet.CQRS.Sample.Migration`](https://github.com/TarekNajem04/Jeninnet.CQRS/tree/main/samples/Jeninnet.CQRS.Sample.Migration).
Every "after" snippet below is represented by that sample or by an existing sample linked in the
section. For NServiceBus, Rebus, and CAP, continue with the
[second-tier migration guide](migration-nservicebus-rebus-cap.md).

## Mental model

| Stack | Primary role | Jeninnet.CQRS equivalent |
|---|---|---|
| MediatR | In-process request/notification dispatch | `ICqrsBroker`, `ICommandDispatcher`, `IQueryDispatcher` |
| MassTransit | Broker transport, consumers, sagas, outbox, test harness | `IMessageTransport`, `IMessageTransportHandler`, `SagaStateMachine<TState,TEvent>`, notification outbox, `Jeninnet.CQRS.Testing` |

Before mapping a type, classify the message:

- **Command**: one owner, may change state, may return a result. Use `ICommand<TResult>` or `ICommand`.
- **Query**: one handler, read-only intent. Use `IQuery<TResult>` or `IStreamQuery<TItem>`.
- **Notification**: local fan-out to every handler. Use `INotification`.
- **Transport message**: a broker envelope whose payload is deserialized into one of the above. The
  transport delivers it; the application decides whether it becomes a command or a notification.

## MediatR mapping

| MediatR | Jeninnet.CQRS | Migration note |
|---|---|---|
| `IRequest<TResponse>` | `ICommand<TResponse>` or `IQuery<TResponse>` | Choose command vs query by intent; both are typed requests. |
| `IRequest` | `ICommand` | Void commands return `Unit` internally. |
| `IRequestHandler<TRequest,TResponse>` | `ICommandHandler<TRequest,TResponse>` or `IQueryHandler<TRequest,TResponse>` | `Handle` becomes `HandleAsync(TRequest, CancellationToken)`. |
| `IRequestHandler<TRequest>` | `ICommandHandler<TRequest>` | Return `Task<Unit>` with `Unit.Value`. |
| `INotification` | `INotification` | Same fan-out concept. |
| `INotificationHandler<TNotification>` | `INotificationHandler<TNotification>` | `Handle` becomes `HandleAsync`. |
| `IStreamRequest<T>` | `IStreamQuery<T>` | Implement `IStreamQueryHandler<TQuery,TItem>`. |
| `IPipelineBehavior<TRequest,TResponse>` | `IPipelineBehavior<TRequest,TResponse>` | Same ordering concept; register the behavior explicitly. |
| `ISender.Send` / `IMediator.Send` | `ICqrsBroker.DispatchAsync` or a focused dispatcher | Commands and queries share the broker façade. |
| `IPublisher.Publish` | `ICqrsBroker.PublishAsync` | Local notifications only; broker publish is `IMessageTransport`. |
| `AddMediatR(...)` | `AddCqrs()` | Source-generated registration; `AddCqrsByReflection()` exists for legacy discovery and is not AOT-friendly. |
| `RequestExceptionHandler` / `RequestExceptionAction` | `ICqrsExceptionHandler<TRequest,TResponse>` / `ICqrsExceptionAction<TRequest>` | The exception policy runs around the resolved handler. |

### Request and handler

Before (illustrative MediatR code; the package is not referenced by this repository):

```csharp
public sealed record CreateOrder(string CustomerId) : IRequest<Guid>;

public sealed class CreateOrderHandler : IRequestHandler<CreateOrder, Guid> {
    public Task<Guid> Handle(CreateOrder request, CancellationToken cancellationToken) =>
        Task.FromResult(Guid.NewGuid());
}

services.AddMediatR(configuration =>
    configuration.RegisterServicesFromAssemblyContaining<Program>());

var id = await mediator.Send(new CreateOrder("C-1"), cancellationToken);
```

After (compiled in the migration sample):

```csharp
public sealed record PlaceOrder(string OrderId) : ICommand<string>;

public sealed class PlaceOrderHandler(ICqrsBroker broker) : ICommandHandler<PlaceOrder, string> {
    public async Task<string> HandleAsync(PlaceOrder command, CancellationToken cancellationToken) {
        await broker.PublishAsync(new OrderPlaced(command.OrderId), cancellationToken).ConfigureAwait(false);

        return command.OrderId;
    }
}

builder.Services.AddCqrs();
var orderId = await broker.DispatchAsync<PlaceOrder, string>(new PlaceOrder("order-1"), cancellationToken);
```

The handler is still a normal DI type. `AddCqrs()` generates the registration for handlers in the
current compilation; register handlers in other assemblies explicitly or use the reflection
fallback during a staged migration.

### Notification

Before (illustrative):

```csharp
public sealed record OrderPlaced(string OrderId) : INotification;

public sealed class OrderPlacedHandler : INotificationHandler<OrderPlaced> {
    public Task Handle(OrderPlaced notification, CancellationToken cancellationToken) =>
        Task.CompletedTask;
}

await publisher.Publish(new OrderPlaced(orderId), cancellationToken);
```

After (compiled in the migration sample):

```csharp
public sealed record OrderPlaced(string OrderId) : INotification;

public sealed class OrderPlacedHandler(MigrationLog log) : INotificationHandler<OrderPlaced> {
    public Task HandleAsync(OrderPlaced notification, CancellationToken cancellationToken) {
        log.Notifications.Add(notification.OrderId);

        return Task.CompletedTask;
    }
}

await broker.PublishAsync(new OrderPlaced(orderId), cancellationToken);
```

`PublishAsync` runs every registered `INotificationHandler<T>` and the configured notification
observers, such as sagas. It is an in-process publish; use `IMessageTransport.PublishAsync` when
the message must leave the process.

### Pipeline behavior

The generic shape is intentionally familiar:

```csharp
public sealed class TimingBehavior<TRequest, TResponse>(ILogger<TimingBehavior<TRequest, TResponse>> logger)
    : IPipelineBehavior<TRequest, TResponse>
    where TRequest : notnull {
    private static readonly Action<ILogger, string, TimeSpan, Exception?> _handled =
        LoggerMessage.Define<string, TimeSpan>(
            LogLevel.Information,
            new EventId(0, "Timing"),
            "Handled {Request} in {Elapsed}.");

    public async Task<TResponse> HandleAsync(
        TRequest request,
        Func<TRequest, CancellationToken, Task<TResponse>> next,
        CancellationToken cancellationToken) {
        var started = TimeProvider.System.GetTimestamp();
        var response = await next(request, cancellationToken).ConfigureAwait(false);
        _handled(logger, typeof(TRequest).Name, TimeProvider.System.GetElapsedTime(started), null);

        return response;
    }
}
```

Register it with `services.AddTransient(typeof(IPipelineBehavior<,>), typeof(TimingBehavior<,>));`
or use the built-in `AddCqrsMetricsBehavior`, `AddCqrsErrorHandlingBehavior`, and
`AddCqrsValidationBehavior` extensions where they fit.

## MassTransit mapping

MassTransit combines transport, consumer dispatch, saga orchestration, outbox, and test harness in
one stack. `Jeninnet.CQRS` keeps those concerns in separate packages and explicit types.

| MassTransit | Jeninnet.CQRS | Migration note |
|---|---|---|
| `IBus` / `IPublishEndpoint` | `IMessageTransport` | `PublishAsync`/`SendAsync` are broker operations. |
| `ISendEndpointProvider.GetSendEndpoint` | `IMessageTransport.SendAsync` + transport topology | Point-to-point sends use the configured queue/topic. |
| `IConsumer<T>` | `IMessageTransportHandler` + `ICommandHandler<T>` or `INotificationHandler<T>` | The transport handler deserializes the envelope; the application handler owns business logic. |
| `ConsumeContext<T>` | `TransportEnvelope` + `TransportMessageReader` | Envelope metadata covers message id, correlation, causation, tenant, headers, and version. |
| `IConsumerDefinition<T>` / receive endpoint config | provider-specific transport registration + `ConfigureEndpoint<TMessage>` | Topology and retry policy stay in the transport package. |
| `MassTransitStateMachine<TState>` | `SagaStateMachine<TState,TEvent>` | State is an explicit table; no convention-based state discovery. |
| `Event<TMessage>` | `Correlate<TMessage>(eventId, correlationId)` | Declare the event enum and correlation in `Configure()`. |
| `Initially(...)` / `During(...)` / `When(...)` | `Initially()` / `InState(...)` on the correlated event | The transition source state is explicit. |
| `TransitionTo(...)` | `TransitionTo(...)` | Same vocabulary. |
| `Publish(...)` / `Send(...)` in a saga | `Publish(...)` / `Send(...)` on the transition | Follow-ups run after the state transition commits. |
| `Schedule(...)` | `Schedule<TTimeout>(...)` | Requires the deferred scheduler registration. |
| `AddMassTransit(...)` | `AddCqrs()` + the selected transport extension (`AddCqrsRabbitMq`, `AddCqrsKafka`, ...) + `AddCqrsSagas<TSaga>()` | Compose only the packages you need. |
| `AddEntityFrameworkOutbox` / `UseBusOutbox` | `AddCqrsNotificationOutbox()` or `AddCqrsEfNotificationOutbox(...)` | Notification staging; at-least-once delivery. Use `AddCqrsOutboxRelay<TTransport>()` to relay to a broker. |
| `InMemoryTestHarness` / `ITestHarness` | `AddCqrsTestHarness()` + `BuildCqrsTestHostAsync()` | Records consumed, published, sent, scheduled, and saga messages. |
| `ConsumeContext` headers | `TransportMessageOptions` / `TransportEnvelope.Headers` | Headers are transport-neutral strings. |
| Retry / redelivery policy | provider endpoint retry policy + dead-letter configuration | See the selected transport page. |
| Claim check / `MessageData` | `Jeninnet.CQRS.ClaimCheck` packages | File, Azure Blob, and Amazon S3 providers exist. |
| Request/response | `AddCqrsRequestResponse()` | Broker-independent request/reply with the durable inbox option. |

### Consumer

Before (illustrative MassTransit code; the package is not referenced by this repository):

```csharp
public sealed class OrderPlacedConsumer : IConsumer<OrderPlaced> {
    public Task Consume(ConsumeContext<OrderPlaced> context) =>
        Task.CompletedTask;
}

services.AddMassTransit(bus =>
    bus.AddConsumer<OrderPlacedConsumer>());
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

The transport handler is the MassTransit `IConsumer<T>` replacement. It is deliberately small:
deserialize with the content-type registry, then dispatch to the application contract. If the
message is a command, inject `ICommandDispatcher` and call `DispatchAsync`; if it is an event, use
`ICqrsBroker.PublishAsync` or `INotificationPublisher`. Add inbox/idempotency when the broker
delivers at-least-once.

### Saga

Before (illustrative MassTransit code):

```csharp
public sealed class OrderState : SagaStateMachineInstance {
    public Guid CorrelationId { get; set; }
    public string CurrentState { get; set; } = string.Empty;
}

public sealed class OrderStateMachine : MassTransitStateMachine<OrderState> {
    public Event<OrderPlaced> OrderPlaced { get; private set; } = null!;
    public State AwaitingPayment { get; private set; } = null!;

    public OrderStateMachine() {
        InstanceState(state => state.CurrentState);
        Event(() => OrderPlaced, binding => binding.CorrelateById(context => context.Message.OrderId));
        Initially(When(OrderPlaced).TransitionTo(AwaitingPayment).Publish(context => new ReserveStock(context.Message.OrderId)));
    }
}

services.AddMassTransit(bus =>
    bus.AddSagaStateMachine<OrderStateMachine, OrderState>().InMemoryRepository());
```

After (compiled in the migration sample):

```csharp
public sealed class OrderSagaState : ISagaState {
    public string CurrentState { get; set; } = string.Empty;
    public string OrderId { get; set; } = string.Empty;
    public string PaymentId { get; set; } = string.Empty;
}

public enum OrderEvent {
    Placed = 0,
    PaymentTaken = 1,
}

public sealed class OrderSaga : SagaStateMachine<OrderSagaState, OrderEvent> {
    protected override void Configure() {
        Initially("AwaitingPayment");

        Correlate<OrderPlaced>(OrderEvent.Placed, static message => message.OrderId)
            .Initially()
            .Then(static (state, message) => state.OrderId = message.OrderId)
            .TransitionTo("AwaitingPayment")
            .Publish(static (state, _) => new ReserveStock(state.OrderId));

        Correlate<PaymentTaken>(OrderEvent.PaymentTaken, static message => message.OrderId)
            .InState("AwaitingPayment")
            .Then(static (state, message) => state.PaymentId = message.PaymentId)
            .TransitionTo("Completed")
            .Completed()
            .Publish(static (state, _) => new ShipOrder(state.OrderId));
    }
}

builder.Services.AddCqrsSagas<OrderSaga>();
```

Saga follow-ups execute after the transition commits. Register one store: the in-memory default is
fine for tests and single-process samples; use `AddCqrsEfSagas<TSaga>()` when state must survive a
restart. Declare timeouts and compensation explicitly (`Schedule`, `Compensate`); they are part of
the transition table, not hidden conventions.

### Outbox

Before (illustrative MassTransit code):

```csharp
services.AddMassTransit(bus => {
    bus.AddEntityFrameworkOutbox<OrderDbContext>(outbox => {
        outbox.UseSqlServer();
        outbox.UseBusOutbox();
    });
});
```

After (notification outbox; compiled registration in the migration sample):

```csharp
builder.Services.AddCqrsNotificationOutbox();

// Durable EF Core variant:
// builder.Services.AddCqrsEfNotificationOutbox(options => options.UseSqlServer(connectionString));
```

The notification outbox stages `INotification` publications and delivers them at-least-once. Use
`AddCqrsOutboxRelay<TTransport>()` after registering a transport when the staged notifications must
be published to a broker. If the MassTransit outbox also covered command sends, model that command
as a notification plus handler or design the transaction boundary explicitly; command delivery and
notification staging are separate surfaces here.

### Test harness

Before (illustrative MassTransit code):

```csharp
var harness = new InMemoryTestHarness();
await harness.Start();
await harness.InputQueueSendEndpoint.Send(new OrderPlaced("order-1"));
(await harness.Consumed.Any<OrderPlaced>()).Should().BeTrue();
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

`AddCqrsNotifications()` is required when a handler publishes a local notification. The harness
records consumed commands/queries, published notifications, transport sends, scheduled messages,
and saga observations; it is an in-process test double, so keep provider-backed integration tests
for broker and store behavior.

## Compatibility checklist

- [ ] Remove MediatR/MassTransit package references from the migrated project; do not load two
      dispatchers around the same handler.
- [ ] Classify every request as command, query, notification, or transport message before renaming.
- [ ] Replace `Handle` with `HandleAsync` and propagate `CancellationToken`.
- [ ] Replace `Send` with `DispatchAsync`; replace local `Publish` with `ICqrsBroker.PublishAsync`.
- [ ] Register handlers with `AddCqrs()`; use `AddCqrsByReflection()` only for a staged legacy
      migration, and record the AOT consequence.
- [ ] Split each MassTransit consumer into a transport `IMessageTransportHandler` and an application
      command/notification handler.
- [ ] Deserialize envelopes with `TransportMessageReader`; do not reference broker SDK message types
      from application handlers.
- [ ] Rebuild saga state as `ISagaState`; map every event through `Correlate`, and declare
      `Initially`/`InState`, timeouts, and compensation explicitly.
- [ ] Replace the bus outbox with the notification outbox and, when needed, the transport relay;
      keep handlers idempotent because delivery is at-least-once.
- [ ] Replace `InMemoryTestHarness` assertions with `AddCqrsTestHarness`; keep provider integration
      tests for real transport behavior.
- [ ] Move correlation, causation, tenant, partition, and custom headers into
      `TransportMessageOptions` / `TransportEnvelope.Headers`.
- [ ] Pick one transport package per service; keep topology and retry policy in that package.
- [ ] Verify AOT/trimming if the service publishes natively; generated registration and a
      source-generated JSON context are the supported path.
- [ ] Run the [migration sample](https://github.com/TarekNajem04/Jeninnet.CQRS/tree/main/samples/Jeninnet.CQRS.Sample.Migration)
      and the existing package guides before deleting the old stack.

## Migration analyzer

`Jeninnet.CQRS.Analyzers` detects MediatR and MassTransit symbols without referencing either
package. The diagnostics are `Info` by default and link back to this guide.

| ID | Detects | Suggested action | Code fix |
|---|---|---|---|
| `CQRS0010` | MediatR `IRequest`, `IRequestHandler`, `INotification`, `INotificationHandler`, `IPipelineBehavior`, stream requests | Map to the matching Jeninnet contract | Yes for requests/handlers/notifications/streams; pipeline behaviors are review-only |
| `CQRS0011` | MassTransit `IConsumer<T>` | Split into `IMessageTransportHandler` plus application dispatch | Review-only |
| `CQRS0012` | MassTransit state machines | Rebuild as `SagaStateMachine<TState,TEvent>` transitions | Review-only |
| `CQRS0013` | MassTransit outbox registration calls | Review notification outbox and transport relay semantics | Review-only |

Second-tier peers use `CQRS0014`–`CQRS0022`; see the
[NServiceBus, Rebus, and CAP analyzer section](migration-nservicebus-rebus-cap.md#migration-analyzer).

Raise or suppress a rule per project:

```ini
[*.cs]
dotnet_diagnostic.CQRS0010.severity = warning
```

The MediatR request and handler fixes deliberately offer **both** command and query targets; the
choice changes the domain contract, so it stays with the developer. MassTransit consumers, sagas,
and outbox registrations are structural changes, so those diagnostics do not rewrite code. The
analyzer package is compile-time only and adds no runtime dependency to the application.

## Staged migration

1. **In-process first.** Move commands, queries, and notifications behind `ICqrsBroker` while the
   old mediator still owns the remaining slices. Keep contracts separate.
2. **Durability next.** Add the notification outbox, idempotency/inbox, and durable saga store for
   the slices that need restart safety.
3. **Transport last.** Move consumers to `IMessageTransportHandler` one endpoint at a time; keep the
   old bus consuming the same broker until the new handler is verified.
4. **Remove the old registration.** Delete MediatR/MassTransit registration, packages, and test
   harnesses only after the new paths are green in production-like tests.

## AOT and trimming

`AddCqrs()` is source-generated and is the AOT-friendly registration path. `AddCqrsByReflection()`
uses runtime assembly scanning and is not part of the AOT claim. Transport SDKs, OpenAPI, and
ASP.NET Core validation filters have their own trimming guidance; see [AOT and trimming](aot.md)
before publishing natively.

## Limits

- There is no automatic code rewriter; this guide is intentionally a mapping.
- MediatR makes no command/query distinction. The choice changes the handler contract, so make it
  deliberately rather than renaming `IRequest` mechanically.
- A MassTransit consumer combines transport and application concerns. The split here is
  intentional and makes the transport replaceable, but it requires one extra adapter type.
- The notification outbox is not a general command outbox. If a command must be sent through a
  broker inside a transaction, design that boundary explicitly and test the failure path.
- Saga state is explicit; convention-based state discovery is not provided.
- The in-memory test harness proves application flow, not broker delivery, ordering, or
  deduplication guarantees.

## Compiled companion and next reading

- [Migration sample](https://github.com/TarekNajem04/Jeninnet.CQRS/tree/main/samples/Jeninnet.CQRS.Sample.Migration)
- [NServiceBus, Rebus, and CAP migration guide](migration-nservicebus-rebus-cap.md)
- [Getting started](getting-started.md)
- [Concepts](concepts.md)
- [Transports](transports.md)
- [Outbox and inbox](outbox-inbox.md)
- [Sagas](sagas.md)
- [Testing](testing.md)
- [AOT and trimming](aot.md)
- [Jeninnet.CQRS.Analyzers](../packages/jeninnet-cqrs-analyzers.md)
- [Jeninnet.CQRS.Testing](../packages/jeninnet-cqrs-testing.md)
- [Jeninnet.CQRS.Sagas](../packages/jeninnet-cqrs-sagas.md)
- [Jeninnet.CQRS.Idempotency.EntityFrameworkCore](../packages/jeninnet-cqrs-idempotency-entityframeworkcore.md)
