# Create a feature in one command

## Templates

The templates live in the
[repository templates folder](https://github.com/TarekNajem04/Jeninnet.CQRS/tree/main/templates);
they are not published as a separate NuGet package. Run the following from a checkout at the same
tag or branch as the package version.

```bash
dotnet new install ./templates
dotnet new cqrs-command -n CreateOrder --namespace MyApp.Features
dotnet new cqrs-query -n GetOrder --namespace MyApp.Features
dotnet new cqrs-endpoint -n CreateOrder --namespace MyApp.Features
dotnet new cqrs-saga -n OrderSaga --namespace MyApp.Features
dotnet new cqrs-transport-test -n RabbitMq --namespace MyApp.TransportTests
```

The command template writes the command, handler, and a unit test. The query template does the same
for a query. The endpoint template writes a minimal API mapping that uses `MapCqrsCommand`.

## CLI scaffolding

```bash
dotnet tool install --global Jeninnet.CQRS.Cli --version 1.0.0-preview.2
jeninnet-cqrs new command --name CreateOrder --namespace MyApp.Features --dry-run
jeninnet-cqrs new command --name CreateOrder --namespace MyApp.Features
jeninnet-cqrs new endpoint --name CreateOrder --namespace MyApp.Features --output src/Features
jeninnet-cqrs new command --name CreateOrder --namespace MyApp.Features --force
```

- `--dry-run` prints every planned path and writes nothing.
- Without `--force`, an existing file aborts the scaffold.
- `--json` includes `schemaVersion: 1`, the namespace, output directory, and planned files.

## Generated files

```text
CreateOrderCommand.cs
CreateOrderCommandHandler.cs
CreateOrderCommandTests.cs
```

The endpoint template generates its own request record (`CreateOrderRequest`) so it can run
independently. If you already generated the command, use the command type in `CqrsEndpointAttribute`
instead of the template request and keep one contract. The
`Jeninnet.CQRS.Generators` analyzer must be referenced by the project:

```csharp
[CqrsEndpoint(
    typeof(CreateOrderRequest),
    "POST",
    "/api/create-order",
    Name = "CreateOrder",
    Tag = "Orders")]
public static partial class CreateOrderEndpoint {
}
```

The generator emits `CreateOrderEndpoint.Map(app)`, which calls `MapCqrsCommand`, declares the
request body, response, and 400/500 problem responses for OpenAPI, and attaches the operation name,
summary, tags, authorization, tenant, and idempotency metadata declared on the attribute.
Validation runs through the CQRS validation behavior; failures become `ProblemDetails`.

### Source-generated metadata

`CqrsEndpointAttribute` accepts `Name`, `Summary`, `Description`, `Tag`,
`RequireAuthorization`, `AuthorizationPolicy`, `TenantScoped`, `TenantHeader`, `Idempotent`, and
`IdempotencyHeader`. The generated method attaches `CqrsTenantMetadata` and
`CqrsIdempotencyMetadata` so application code and tests can inspect them without reflection.
No runtime endpoint discovery is performed.

## Manual alternative

If you do not want generated files, write the same three pieces by hand and call
`app.MapCqrsCommand<CreateOrder, OrderId>("/orders", "POST")`. Add `RequireAuthorization`,
`WithTags`, and other conventions on the returned builder.

## Verification

1. Build the project.
2. Run the generated test.
3. Send an invalid request and confirm a 400 problem.
4. Open `/openapi/v1.json` and confirm the request/response schemas.

The OpenAPI check assumes `Microsoft.AspNetCore.OpenApi` 11.0.0 and the usual registration:

```csharp
builder.Services.AddOpenApi();
app.MapOpenApi();
```

## Cross-product samples

Focused samples stay in their owning repository. Cross-product showcases use a shared
`Jeninnet.Samples` repository only after two such showcases ship; see
[ADR-0012](../adr/ADR-0012-shared-jeninnet-samples.md).

## Limits

- Templates generate small features, not a domain model.
- Endpoint templates do not add authorization automatically; compose it explicitly.
- The generated test needs MSTest 4.5.3 and `Jeninnet.Assertions` 1.2.0. The repository pins those
  versions centrally; add them explicitly when your host does not use central package management.
