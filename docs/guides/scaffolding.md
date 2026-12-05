# Create a feature in one command

## Templates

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
dotnet tool install --global Jeninnet.CQRS.Cli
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

The endpoint template generates a request record and a mapping extension:

```csharp
public static RouteHandlerBuilder MapCreateOrder(
    this IEndpointRouteBuilder endpoints,
    string pattern = "/api/create-order") =>
    endpoints.MapCqrsCommand<CreateOrderRequest, string>(pattern, "POST");
```

`MapCqrsCommand` declares the request body, response, and 400/500 problem responses for OpenAPI.
Validation runs through the CQRS validation behavior; failures become `ProblemDetails`.

## Manual alternative

If you do not want generated files, write the same three pieces by hand and call
`app.MapCqrsCommand<CreateOrder, OrderId>("/orders", "POST")`. Add `RequireAuthorization`,
`WithTags`, and other conventions on the returned builder.

## Verification

1. Build the project.
2. Run the generated test.
3. Send an invalid request and confirm a 400 problem.
4. Open `/openapi/v1.json` and confirm the request/response schemas.

## Cross-product samples

Focused samples stay in their owning repository. Cross-product showcases use a shared
`Jeninnet.Samples` repository only after two such showcases ship; see
[ADR-0012](../adr/ADR-0012-shared-jeninnet-samples.md).

## Limits

- Templates generate small features, not a domain model.
- Endpoint templates do not add authorization automatically; compose it explicitly.
- The generated test needs the pinned MSTest and `Jeninnet.Assertions` packages.
