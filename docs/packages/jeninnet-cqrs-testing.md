# Jeninnet.CQRS.Testing

CQRS pipeline testing kit: recording broker and specification-style assertions.

## When to use

- Use this package in tests to observe and assert dispatched commands, queries, and notifications.
- Do not reference it from production projects.

## Install

```powershell
dotnet add package Jeninnet.CQRS.Testing --version 1.0.0-preview.3
```

## Target frameworks

`net462;netstandard2.0;net10.0;net11.0`

## Dependencies

Package references:

- `Jeninnet.Assertions`
- `Microsoft.Extensions.DependencyInjection`

## Package guide

﻿# Jeninnet.CQRS.Testing

Test kit for the Jeninnet CQRS pipeline: a recording broker plus specification-style
assertions on top of `Jeninnet.Assertions`.

```csharp
using var scope = provider.CreateScope();
var broker = new TestCqrsBroker(scope.ServiceProvider.GetRequiredService<ICqrsBroker>());

await broker.DispatchAsync(new CreateOrder("O-1"), TestContext.CancellationToken);

broker.ShouldHaveDispatched<CreateOrder>(c => c.Id == "O-1");
broker.ShouldNotHavePublished<OrderShipped>();
```

Register `SpyBehavior<TRequest, TResponse>` with a shared `BehaviorCallLog` to prove pipeline
traversal, then assert `log.ShouldHaveRunBehavior<SpyBehavior<CreateOrder, Unit>>()`.
Failure messages list what was actually dispatched — no `Assert` archaeology.

## In-memory harness

`AddCqrsTestHarness()` wraps the registered broker, adds an in-memory transport, and records
handled commands/queries, published notifications, transport sends, and scheduled messages:

```csharp
await using var host = await new ServiceCollection()
    .AddCqrs()
    .AddCqrsTestHarness()
    .BuildCqrsTestHostAsync();

var result = await host.InvokeAndWaitAsync(new AddProductCommand("Laptop", 1500m));

host.Consumed.Single<AddProductCommand>();
host.Published.Single<ProductAdded>();
host.Sent.Any<ReserveStock>();
host.Scheduled.Single<SendReminder>();
host.Sagas.Single<SagaObservationContext>();
```

`InvokeAndWaitAsync`/`PublishAndWaitAsync` wait until local activity is idle. If the timeout
expires, the exception reports pending work, the last activity instant, and the recorded message
types. Negative assertions read the collections directly and never wait.

For ASP.NET Core integration tests, register the harness through the test host:

```csharp
factory.WithWebHostBuilder(builder =>
    builder.ConfigureTestServices(services => services.AddCqrsTestHarness()));
```

Saga tests can share the host store and clock:

```csharp
using var saga = host.CreateSagaHarness<OrderSagaState, OrderPlaced>(new OrderSaga());
```

A runnable sample lives at `samples/Jeninnet.CQRS.Sample.TestHarness`.

## Batch consumers

`AddCqrsBatchConsumer<T>()` registers a batch handler with the harness transport. Send and publish
return after the envelope is queued, so await a signal from the handler instead of a fixed delay:

```csharp
var services = new ServiceCollection()
    .AddCqrs()
    .AddCqrsTestHarness()
    .AddCqrsBatchConsumer<OrderBatchHandler>();

await using var host = await services.BuildCqrsTestHostAsync();
var transport = host.GetRequiredService<IMessageTransport>();

await transport.SendAsync(new OrderCreated("O-1"), new TransportMessageOptions { MessageId = "o-1" });
await transport.SendAsync(new OrderCreated("O-2"), new TransportMessageOptions { MessageId = "o-2" });

var batch = await host.GetRequiredService<OrderBatchHandler>().NextBatch;
batch.Envelopes.Select(envelope => envelope.MessageId).Should().Equal("o-1", "o-2");
```

- The harness does not add a batch handler's envelopes to `Consumed`; expose a completion signal
  (or the received batches) from the handler and await it.
- Use a small `BatchTimeout` in tests so a partial batch does not wait for the production timeout.
- The shared `TransportBatchContractTests` covers stable order, maximum size, and partial failure
  for the in-memory and Kafka adapters.

## Fault injection

`FaultInjectingTransport` applies a deterministic sequence of drops, duplicates, delays, reorders,
and simulated acknowledgement failures to an inner transport. It is a test seam; production
registration never adds it.

```csharp
var transport = new FaultInjectingTransport(
    innerTransport,
    new FaultInjectionPlan(
        FaultInjectionAction.FailAck,
        FaultInjectionAction.Pass));

await transport.SendAsync(new PlaceOrder("O-1"), typeof(PlaceOrder));
```

- `Drop` accepts the call without delivering it.
- `Duplicate` delivers twice; pair it with an inbox/idempotency store.
- `Delay` uses the plan's `Delay` and an injectable delay hook.
- `Reorder` buffers a window and releases it in reverse; call `FlushAsync` for a partial window.
- `FailAck` delivers once, then throws `TransportFaultException`; an outbox relay retries and
  dead-letters at its poison threshold.
- `Delivered`, `Dropped`, `Duplicated`, and `FailedAcks` expose counters for assertions.

The plan is consumed across send and publish calls; after it is exhausted, delivery passes through.
This is not a broker contract test: keep Docker-backed transport suites for real broker semantics.

## Saga test harness

`SagaTestHarness<TState, TEvent>` builds the real dispatcher around an in-memory store, records
every follow-up command and notification, and returns the typed state after each event. No host,
container, or handler registration is required:

```csharp
using var harness = new SagaTestHarness<OrderSagaState, OrderPlaced>(new OrderSaga());

var created = await harness.When(new OrderPlaced("O-1"));
created.ShouldHaveTransitionedTo("AwaitingPayment");
created.ShouldHavePublished<ReserveStock>(m => m.OrderId == "O-1");

var completed = await harness.WhenAsync(new PaymentTaken("O-1", "P-1"), typeof(PaymentTaken));
completed.ShouldHaveTransitionedTo("Completed");
completed.ShouldHavePublished<ShipOrder>();
```

Pass an `EfSagaStore` as the second constructor argument to exercise durable persistence.
`ISagaRepository<TState>` wraps any `ISagaStore`; the in-memory and EF stores pass the same
repository contract suite, including stale-version rejection.

The recording broker captures follow-up commands and notifications only. It does not execute
batch dispatch; the three `DispatchBatchAsync`/`DispatchQueryBatchAsync` overloads throw
`NotSupportedException` by design. Saga transitions do not use batch dispatch.

## Related packages

- [Jeninnet.CQRS](../packages/jeninnet-cqrs.md)
- [Jeninnet.CQRS.Sagas](../packages/jeninnet-cqrs-sagas.md)
- [Jeninnet.CQRS.Contracts](../packages/jeninnet-cqrs-contracts.md)

## Links

- [Package index](../packages.md)
- [NuGet package](https://www.nuget.org/packages/Jeninnet.CQRS.Testing/)
- [NServiceBus, Rebus, and CAP migration guide](../guides/migration-nservicebus-rebus-cap.md)
- [Source](https://github.com/TarekNajem04/Jeninnet.CQRS/tree/main/src/Jeninnet.CQRS.Testing)
- [Package README](https://github.com/TarekNajem04/Jeninnet.CQRS/blob/main/src/Jeninnet.CQRS.Testing/README.md)
- [API reference](xref:Jeninnet.CQRS)
- [Release notes](../releases/v1.0.0-preview.2.md)
