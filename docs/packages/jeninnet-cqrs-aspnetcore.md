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

## Source-generated endpoint metadata

Decorate an empty `public static partial` endpoint class with `CqrsEndpointAttribute`. The
`Jeninnet.CQRS.Generators` analyzer emits the `Map` extension method at compile time; no runtime
endpoint discovery or reflection is used.

```csharp
[CqrsEndpoint(
    typeof(PlaceOrder),
    "POST",
    "/orders",
    Name = "PlaceOrder",
    Summary = "Places an order.",
    Tag = "Orders",
    AuthorizationPolicy = "orders:write",
    TenantScoped = true,
    Idempotent = true)]
public static partial class PlaceOrderEndpoint {
}

app.PlaceOrderEndpoint.Map(app);
```

`MapCqrsCommand`/`MapCqrsQuery`/`MapCqrsStream` still provide binding, dispatch, validation, and
ProblemDetails. The generated method adds `WithName`, OpenAPI summary/description/tags,
`RequireAuthorization`, `CqrsTenantMetadata`, and `CqrsIdempotencyMetadata`.

## Operations dashboard

`AddCqrsAdminDashboard` and `MapCqrsAdminDashboard` add a read-only operations view over the
outbox, dead-letter, deferred-message, and saga admin stores:

```csharp
builder.Services.AddCqrsAdminDashboard(options => {
    options.PathPrefix = "/_cqrs/admin";
    options.AuthorizationPolicy = "operations";
    options.RequiredRoles = ["cqrs-admin"];
    options.EnableDeadLetterReplay = true;
    options.RequireAntiforgeryToken = true;
});

builder.Services.AddAuthentication("Cookies").AddCookie();
builder.Services.AddAuthorization(options =>
    options.AddPolicy("operations", policy => policy.RequireAuthenticatedUser()));

app.UseAuthentication();
app.UseAuthorization();
app.MapCqrsAdminDashboard();
```

`AllowRemote` requires `AuthorizationPolicy` or `RequiredRoles`; mapping throws otherwise. Remote
authorization runs before store access. Configure `ForwardedHeaders` with known proxies when the
dashboard sits behind one, and keep `AllowRemote` off by default. `RequireAntiforgeryToken` protects
the replay POST for cookie-authenticated deployments.

Open `/_cqrs/admin` in a browser. The HTML page polls the JSON API every five seconds and has no
external script, style, or font dependency.

| Method | Path | Purpose |
|---|---|---|
| GET | `/_cqrs/admin` | HTML dashboard |
| GET | `/_cqrs/admin/api/snapshot` | Lists all four stores |
| GET | `/_cqrs/admin/api/outbox/{key}` | One row with redacted headers |
| GET | `/_cqrs/admin/api/dead-letters/{key}` | One dead letter |
| GET | `/_cqrs/admin/api/deferred/{key}` | One deferred message |
| GET | `/_cqrs/admin/api/sagas/{stateType}/{id}` | One saga |
| GET | `/_cqrs/admin/api/sagas/timeline/{stateType}/{id}` | Ordered saga timeline |
| POST | `/_cqrs/admin/api/dead-letters/replay?key={key}` | Explicit replay; disabled by default |

List filters: `tenant`, `type`, `status`, `correlation`, `newer-than`, `older-than`, `limit`, and
`offset`. `limit` defaults to 50 and is clamped to `MaxLimit` (200 by default). Add `stuck=true` to
keep only active sagas older than `SagaStuckAfter` (ten minutes by default). The timeline is
available when `AddCqrsSagaTimeline()` or `AddCqrsEfSagaTimeline()` is registered.

Safety defaults:

- Loopback-only. `AllowRemote` requires `AuthorizationPolicy` or `RequiredRoles` and a trusted
  authenticated reverse proxy.
- No payloads. Detail endpoints return `null` payloads unless `AllowPayloadInspection` is enabled;
  then the caller must also pass `includePayload=true`. Sensitive headers are always `***`.
- Replay is the only mutation. It is disabled unless `EnableDeadLetterReplay` is set, and it is
  at-least-once; the handler must be idempotent.
- Unregistered stores list as empty; their detail endpoints return 501.
- Responses set `Cache-Control: no-store`, `X-Content-Type-Options: nosniff`, and the page sets a
  restrictive content security policy.

The dashboard uses runtime JSON serialization and is not part of the NativeAOT certification.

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
