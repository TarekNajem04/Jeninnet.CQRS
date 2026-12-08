# Testing

## Problem

Prove message flow and handler behavior without fragile infrastructure-heavy tests for every case.

## Package

- `Jeninnet.CQRS.Testing`

## Typical setup

```powershell
dotnet add package Jeninnet.CQRS.Testing --version 1.0.0-preview.2
```

Use the in-memory harness for handler and cascading-message tests, or `TestCqrsBroker` directly
when you already own the broker. Use spies/behavior logs for pipeline traversal.

## In-memory harness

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

- `Consumed` includes handled commands and queries.
- `Sent` and `Published` split transport sends from local notifications.
- `Scheduled` records scheduler calls when `IMessageScheduler` is registered.
- `Sagas` records observed saga transitions when saga observation is active.
- `WaitForIdleAsync` throws a timeout with pending work, last activity, and recorded types.
- Negative assertions read collections directly; they never wait for an inactivity timeout.

ASP.NET Core integration tests can register the harness through `ConfigureTestServices`:

```csharp
factory.WithWebHostBuilder(builder =>
    builder.ConfigureTestServices(services => services.AddCqrsTestHarness()));
```

Saga tests can share the host store and clock with
`host.CreateSagaHarness<OrderSagaState, OrderPlaced>(new OrderSaga())`.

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

## Sample

`samples/Jeninnet.CQRS.Sample.TestHarness` contains runnable handler, cascading-dispatch, and
saga tests using the harness.

## Example

```csharp
using var scope = provider.CreateScope();
var broker = new TestCqrsBroker(scope.ServiceProvider.GetRequiredService<ICqrsBroker>());
await broker.DispatchAsync(new CreateOrder("O-1"), TestContext.CancellationToken);
broker.ShouldHaveDispatched<CreateOrder>(c => c.Id == "O-1");
```

## Verification

- Assert expected messages were dispatched/published.
- Assert no unexpected side-channel message was emitted.
- Keep provider integration tests for real broker/store behavior.

## Limits and notes

- Test broker assertions do not replace integration tests for transports/stores.
- Docker-backed integration tests are inconclusive when Docker is unavailable and
  `CQRS_REQUIRE_DOCKER` is unset. Set `CQRS_REQUIRE_DOCKER=1` to fail instead; CI sets it on Linux
  runners so a broker suite cannot be skipped silently.

## Links

- [Jeninnet.CQRS.Testing](../packages/jeninnet-cqrs-testing.md)
- [Shared transport contracts](https://github.com/TarekNajem04/Jeninnet.CQRS/tree/main/tests/shared/Jeninnet.CQRS.Transport.Contracts)
- [NServiceBus, Rebus, and CAP migration guide](migration-nservicebus-rebus-cap.md)
