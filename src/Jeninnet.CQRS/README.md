# Jeninnet.CQRS

Core runtime for the Jeninnet CQRS family: source-generated handler registration, a unified
`ICqrsBroker`, command/query/notification dispatch, pipeline behaviors, durable delivery
primitives, sagas, scheduling, tenancy, and transport abstractions for .NET 10 and .NET 11.

## Install

```powershell
dotnet add package Jeninnet.CQRS --version 1.0.0-preview.2
dotnet add package Jeninnet.CQRS.Generators --version 1.0.0-preview.2
dotnet add package Microsoft.Extensions.DependencyInjection --version 11.0.0
```

The generator package emits `AddCqrs()` and the deferred-envelope registry; no runtime assembly
scanning is required. An ASP.NET Core host already provides
`Microsoft.Extensions.DependencyInjection`.

## Quick start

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

Expected output: `id=1; name=Gaming Laptop; price=1500`.

## Registration and dispatch

- `services.AddCqrs()` is generated from the handlers in the current assembly. Use
  `AddCqrsByReflection()` only when runtime scanning is acceptable; it is not AOT-friendly.
- `ICqrsBroker.DispatchAsync` resolves one handler for a command or query. Notifications fan out
  to every handler.
- Commands without a result implement `ICommand`; result commands implement `ICommand<TResult>`.
  Queries implement `IQuery<TResult>`.
- Pipeline behaviors compose in registration order. Open generic behaviors must be registered
  explicitly as open generics; the generator skips them.
- Handlers and behaviors receive the caller's `CancellationToken` end to end.

## Durability, transports, and sagas

- The core package includes in-memory outbox, dead-letter, deferred-delivery, scheduler, inbox,
  and saga stores for development and tests.
- The EF Core packages under `Jeninnet.CQRS.Idempotency.EntityFrameworkCore` and
  `Jeninnet.CQRS.Sagas.EntityFrameworkCore` persist the same contracts. Delivery remains
  at-least-once; consumers must be idempotent.
- `IMessageBatchTransportHandler` adds opt-in bounded-batch consumption for the in-memory and
  Kafka transports; return one result per envelope to preserve per-message acknowledgement.
- Transports, serializers, result adapters, validation, caching, resilience, and observability are
  opt-in packages. See the [package index](https://tareknajem04.github.io/Jeninnet.CQRS/packages.html)
  and the [transports guide](https://tareknajem04.github.io/Jeninnet.CQRS/guides/transports.html).
- The generated registration and in-memory dispatch path are NativeAOT-friendly; the admin
  dashboard and runtime JSON surfaces are not part of the AOT certification.

## Links

- [Documentation](https://tareknajem04.github.io/Jeninnet.CQRS/)
- [Getting started](https://tareknajem04.github.io/Jeninnet.CQRS/guides/getting-started.html)
- [API reference](https://tareknajem04.github.io/Jeninnet.CQRS/api/toc.html)
- [Release notes](https://github.com/TarekNajem04/Jeninnet.CQRS/blob/main/docs/releases/v1.0.0-preview.2.md)
- [NuGet package](https://www.nuget.org/packages/Jeninnet.CQRS/)
