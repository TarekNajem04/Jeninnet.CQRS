# Jeninnet.CQRS.AspNetCore

ASP.NET Core minimal-API endpoint mapping for the Jeninnet CQRS broker.

## When to use

- Use this package to expose CQRS handlers through ASP.NET Core minimal API endpoints.
- Do not use it outside ASP.NET Core hosting, and do not put HTTP concerns inside handlers.

## Install

```powershell
dotnet add package Jeninnet.CQRS.AspNetCore --version 1.0.0-preview.2
```

## Target frameworks

`net10.0;net11.0`

## Dependencies

Package references:

- No external package dependencies declared in the project file (besides shared build/analyzer configuration).

## Package guide

Minimal-API endpoint mapping for the Jeninnet CQRS broker: one line per endpoint, with JSON
binding from the body/route/query, `ProblemDetails` for validation and unexpected failures, and
streaming `IAsyncEnumerable<T>` responses.

```csharp
builder.Services.AddCqrsEndpoints();

app.MapCqrsCommand<PlaceOrder, OrderId>("/orders", HttpMethods.Post);
app.MapCqrsCommand<CancelOrder>("/orders/{OrderId}", HttpMethods.Delete);
app.MapCqrsQuery<GetOrder, Order>("/orders/{OrderId}");
app.MapCqrsStream<StreamOrders, Order>("/orders/stream");
```

Commands bind a JSON body overlaid with route values (route wins) and query-string values, so a
bodyless `DELETE /orders/{id}` can bind `CancelOrder(string OrderId)`. Queries and streams bind
from route/query only. Every helper returns `RouteHandlerBuilder`, so
`RequireAuthorization`, `WithTags`, and other ASP.NET Core conventions compose normally.

- `ValidationException` becomes a 400 `ValidationProblemDetails` keyed by member name.
- Other exceptions become a 500 problem without leaking the message.
- Configure `CqrsEndpointOptions.ExceptionHandler` to map exceptions yourself.
- Streaming writes a JSON array incrementally; failures after the response starts propagate to
  the server.

## Related packages

- [Jeninnet.CQRS](../packages/jeninnet-cqrs.md)
- [Jeninnet.CQRS.Validation](../packages/jeninnet-cqrs-validation.md)

## Architecture decisions

- [ADR-0005](../adr/ADR-0005-aspnetcore-netstandard2.md)

## Links

- [Package index](../packages.md)
- [Source](https://github.com/TarekNajem04/Jeninnet.CQRS/tree/main/src/Jeninnet.CQRS.AspNetCore)
- [Package README](https://github.com/TarekNajem04/Jeninnet.CQRS/blob/main/src/Jeninnet.CQRS.AspNetCore/README.md)
- [API reference](xref:Jeninnet.CQRS)
- [Release notes](../releases/v1.0.0-preview.2.md)
