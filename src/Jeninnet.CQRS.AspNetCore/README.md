# Jeninnet.CQRS.AspNetCore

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

## OpenAPI metadata

`MapCqrsCommand` declares the request body (`Accepts<TCommand>`), response (`Produces<TResult>`), and
400/500 problem responses. `MapCqrsQuery` declares the response. Add tags, authorization, and other
metadata on the returned `RouteHandlerBuilder`.

## Operations dashboard

`AddCqrsAdminDashboard` and `MapCqrsAdminDashboard` add an operations view over the
outbox, dead-letter, deferred-message, inbox, scheduler, jobs, and saga admin stores:

```csharp
builder.Services.AddCqrsAdminDashboard(options => {
    options.PathPrefix = "/_cqrs/admin";
    options.EnableDeadLetterReplay = true;
    options.EnableSagaActions = true; // machine-declared actions only
});

app.MapCqrsAdminDashboard().RequireAuthorization("operations");
```

Open `/_cqrs/admin` in a browser. The HTML page polls the JSON API every five seconds and has no
external script, style, or font dependency.

| Method | Path | Purpose |
|---|---|---|
| GET | `/_cqrs/admin` | HTML dashboard |
| GET | `/_cqrs/admin/api/snapshot` | Lists all seven stores and their status |
| GET | `/_cqrs/admin/api/outbox/{key}` | One row with redacted headers |
| GET | `/_cqrs/admin/api/dead-letters/{key}` | One dead letter |
| GET | `/_cqrs/admin/api/deferred/{key}` | One deferred message |
| GET | `/_cqrs/admin/api/inbox/{id}?tenant={tenant}` | One inbox row (no payload) |
| GET | `/_cqrs/admin/api/scheduler/{key}?tenant={tenant}` | One schedule |
| GET | `/_cqrs/admin/api/jobs/{id}` | One background job |
| GET | `/_cqrs/admin/api/sagas/{stateType}/{id}` | One saga |
| GET | `/_cqrs/admin/api/sagas/timeline/{stateType}/{id}` | Ordered saga timeline |
| GET | `/_cqrs/admin/api/sagas/{stateType}/{sagaId}/actions` | Declared saga actions; disabled by default |
| POST | `/_cqrs/admin/api/sagas/{stateType}/{sagaId}/actions/{action}` | Execute one declared saga action |
| POST | `/_cqrs/admin/api/dead-letters/replay?key={key}` | Explicit replay; disabled by default |

List filters: `tenant`, `type`, `status`, `correlation`, `newer-than`, `older-than`, `limit`, and
`offset`. `limit` defaults to 50 and is clamped to `MaxLimit` (200 by default). Add `stuck=true` to
keep only active sagas older than `SagaStuckAfter` (ten minutes by default). The inbox has no
message type, correlation id, or payload; scheduler status is `leased`/`due`/`scheduled` and its
date range is the next run; jobs status is the lifecycle status and its date range is the last
update. The timeline is available when `AddCqrsSagaTimeline()` or `AddCqrsEfSagaTimeline()` is
registered.

Safety defaults:

- Loopback-only. `AllowRemote` must stay off unless the route group also has authorization and a
  trusted reverse proxy.
- No payloads. Detail endpoints return `null` payloads unless `AllowPayloadInspection` is enabled;
  then the caller must also pass `includePayload=true`. Sensitive headers are always `***`.
- Replay and saga actions are the only mutations. Dead-letter replay is disabled unless
  `EnableDeadLetterReplay` is set; saga actions are disabled unless `EnableSagaActions` is set and
  the machine declares the action. Both remain at-least-once, and handlers/retry commands must be
  idempotent.
- Unregistered stores list as empty, the `stores` snapshot entry reports `registered: false`, and
  their detail endpoints return 501.
- Responses set `Cache-Control: no-store`, `X-Content-Type-Options: nosniff`, and the page sets a
  restrictive content security policy.

The dashboard uses runtime JSON serialization and is not part of the NativeAOT certification.

## Scaffolding

The repository ships item templates and a CLI scaffold command:

```bash
dotnet new install ./templates
dotnet new cqrs-command -n CreateOrder --namespace MyApp.Features
dotnet new cqrs-endpoint -n CreateOrder --namespace MyApp.Features

jeninnet-cqrs new command --name CreateOrder --namespace MyApp.Features --dry-run
```

Both paths generate small, readable files; the endpoint template uses `MapCqrsCommand`, so
validation and ProblemDetails remain the framework defaults.
