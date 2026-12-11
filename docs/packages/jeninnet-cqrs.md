# Jeninnet.CQRS

Core runtime for the Jeninnet CQRS family: source-generated handler registration, a unified
`ICqrsBroker`, command/query/notification dispatch, pipeline behaviors, durable delivery
primitives, sagas, scheduling, tenancy, and transport abstractions for .NET 10 and .NET 11.

## When to use

- Use this package for the in-process CQRS core: commands, queries, notifications, handlers,
  pipeline behaviors, durable stores, sagas, scheduling, and transport contracts.
- Add optional packages only for the capability you need: validation, caching, resilience,
  diagnostics, EF Core persistence, ASP.NET Core endpoints, serializers, or a broker transport.
- Do not use the reflection registration path when NativeAOT or trimming is a requirement; use the
  source-generated `AddCqrs()` path instead.

## Install

```powershell
dotnet add package Jeninnet.CQRS --version 1.0.0-preview.3
dotnet add package Jeninnet.CQRS.Generators --version 1.0.0-preview.3
dotnet add package Microsoft.Extensions.DependencyInjection --version 11.0.0
```

The generator package emits `AddCqrs()` and the deferred-envelope registry. An ASP.NET Core host
already provides `Microsoft.Extensions.DependencyInjection`.

## Target frameworks

`net462;netstandard2.0;net10.0;net11.0`

## Dependencies

Package references:

- `Microsoft.Bcl.AsyncInterfaces`
- `System.Diagnostics.DiagnosticSource`
- `System.Memory`
- `System.Text.Json`
- `System.Threading.Tasks.Extensions`
- `Microsoft.Extensions.Configuration.Binder`
- `Microsoft.Extensions.DependencyInjection.Abstractions`
- `Microsoft.Extensions.Hosting.Abstractions`
- `Microsoft.Extensions.Logging.Abstractions`
- `Microsoft.Extensions.Options`

## Package guide

### Quick start

```csharp
using Jeninnet.CQRS.Extensions;
using Jeninnet.CQRS.Interfaces;
using Microsoft.Extensions.DependencyInjection;

var services = new ServiceCollection();
services.AddCqrs(); // source-generated registration
using var provider = services.BuildServiceProvider();
using var scope = provider.CreateScope();
var broker = scope.ServiceProvider.GetRequiredService<ICqrsBroker>();

var id = await broker.DispatchAsync<AddProductCommand, int>(new("Gaming Laptop", 1500m));
var product = await broker.DispatchAsync<GetProductQuery, Product>(new(id));

Console.WriteLine($"id={id}; name={product.Name}; price={product.Price}");

public sealed record AddProductCommand(string Name, decimal Price) : ICommand<int>;
public sealed record GetProductQuery(int Id) : IQuery<Product>;
public sealed record Product(int Id, string Name, decimal Price);

public sealed class AddProductHandler : ICommandHandler<AddProductCommand, int> {
    public Task<int> HandleAsync(AddProductCommand command, CancellationToken ct) =>
        Task.FromResult(1);
}

public sealed class GetProductHandler : IQueryHandler<GetProductQuery, Product> {
    public Task<Product> HandleAsync(GetProductQuery query, CancellationToken ct) =>
        Task.FromResult(new Product(query.Id, "Gaming Laptop", 1500m));
}
```

Expected output: `id=1; name=Gaming Laptop; price=1500`. The same flow is built from a clean
project in [Getting started](../guides/getting-started.md) and in
`samples/Jeninnet.CQRS.Sample.Console`.

### Registration and dispatch

- `services.AddCqrs()` is generated from the handlers in the current assembly. Use
  `AddCqrsByReflection()` only when runtime scanning is acceptable; it is not AOT-friendly.
- `ICqrsBroker.DispatchAsync` resolves one handler for a command or query. Notifications fan out
  to every handler.
- Commands without a result implement `ICommand`; result commands implement `ICommand<TResult>`.
  Queries implement `IQuery<TResult>`.
- Pipeline behaviors compose in registration order. Open generic behaviors must be registered
  explicitly as open generics; the generator skips them.
- Handlers and behaviors receive the caller's `CancellationToken` end to end.

### Durability, transports, and sagas

- The core package includes in-memory outbox, dead-letter, deferred-delivery, scheduler, inbox,
  and saga stores for development and tests.
- `Jeninnet.CQRS.Idempotency.EntityFrameworkCore` and `Jeninnet.CQRS.Sagas.EntityFrameworkCore`
  persist the same contracts. Delivery remains at-least-once; consumers must be idempotent.
- `IMessageBatchTransportHandler` adds opt-in bounded-batch consumption for the in-memory and
  Kafka transports; return one result per envelope to preserve per-message acknowledgement.
- Transports, serializers, result adapters, validation, caching, resilience, and observability are
  opt-in packages. See the [package index](../packages.md) and the
  [transports guide](../guides/transports.md).
- The generated registration and in-memory dispatch path are NativeAOT-friendly; the admin
  dashboard and runtime JSON surfaces are not part of the AOT certification.

### Transactional command outbox

The shared notification outbox also exposes `ICommandOutbox` for void commands. Register
`AddCqrsNotificationOutbox()` (or `AddCqrsOutboxRelay<TTransport>()`) with
`AddCqrsTransactionBehavior()`, then stage a command next to the business writes:

```csharp
public sealed class PlaceOrderHandler(ICommandOutbox outbox) : ICommandHandler<PlaceOrder> {
    public async Task<Unit> HandleAsync(PlaceOrder command, CancellationToken cancellationToken) {
        await outbox.StageAsync(
            new ReserveStock(command.OrderId),
            new OutboxCommandOptions {
                DeliveryMode = TransportDeliveryMode.Send,
                MessageVersion = 2,
            },
            cancellationToken);
        return Unit.Value;
    }
}
```

Commands are sent or published through the registered `IMessageTransport` after commit, with the
same lease, retry, dead-letter, and restart behavior as notifications. Delivery is at-least-once;
consumers must be idempotent. Result commands are unsupported because a durable send cannot return
a response. See the outbox guide for the durability window and ordering limits.

### Distributed trace context

`TransportHeaders` defines the W3C `traceparent`, `tracestate`, and `baggage` names.
`TransportTraceContext` captures the current activity into an envelope and a durable encoded shape;
`ITraceContextCarrier` marks outbox, deferred, recurring, dead-letter, and scheduler envelopes that
preserve it. `TransportMessageOptions.TraceContext` lets a relay republish the original producer
context. Register `AddCqrsDiagnostics()` to start the `Transport.Consume` consumer span on the
receive pipeline; without it, headers and durable context still flow but no span is produced.

## Related packages

- [Jeninnet.CQRS.Contracts](../packages/jeninnet-cqrs-contracts.md)
- [Jeninnet.CQRS.Generators](../packages/jeninnet-cqrs-generators.md)
- [Jeninnet.CQRS.Analyzers](../packages/jeninnet-cqrs-analyzers.md)

## Links

- [Package index](../packages.md)
- [NuGet package](https://www.nuget.org/packages/Jeninnet.CQRS/)
- [Getting started](../guides/getting-started.md)
- [Source](https://github.com/TarekNajem04/Jeninnet.CQRS/tree/main/src/Jeninnet.CQRS)
- [Package README](https://github.com/TarekNajem04/Jeninnet.CQRS/blob/main/src/Jeninnet.CQRS/README.md)
- [API reference](xref:Jeninnet.CQRS)
- [Release notes](../releases/v1.0.0-preview.2.md)
