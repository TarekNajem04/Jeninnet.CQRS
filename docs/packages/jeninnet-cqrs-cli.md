# Jeninnet.CQRS.Cli

Developer diagnostics CLI for Jeninnet CQRS applications.

## When to use

- Use it to inspect an application assembly without starting the host.
- Use it in CI for stable `--json` diagnostics.
- Do not reference it from production runtime projects.

## Install

```powershell
dotnet tool install --global Jeninnet.CQRS.Cli --version 1.0.0-preview.3
```

## Target frameworks

`net10.0;net11.0`

## Dependencies

Project references:

- `Jeninnet.CQRS`
- `Jeninnet.CQRS.Diagnostics`

## Package guide

The CLI is a global .NET tool for diagnostics, code-generation previews, schema export, and admin
operations. It reads a built application assembly; it is not a runtime dependency of the
application.

## Commands

```bash
jeninnet-cqrs doctor --assembly path/to/App.dll
jeninnet-cqrs describe --assembly path/to/App.dll
jeninnet-cqrs describe-handlers PlaceOrder --assembly path/to/App.dll
jeninnet-cqrs describe-routing PlaceOrder --assembly path/to/App.dll --explain
jeninnet-cqrs describe-routing --all --assembly path/to/App.dll --json
jeninnet-cqrs codegen preview handler --assembly path/to/App.dll
jeninnet-cqrs codegen preview endpoint --assembly path/to/App.dll
jeninnet-cqrs check-env --json
jeninnet-cqrs upgrade-check --assembly path/to/App.dll --json
jeninnet-cqrs schema export --assembly path/to/App.dll --output contracts/schema.json
jeninnet-cqrs schema export --assembly path/to/App.dll --format json-schema --output contracts/messages.schema.json
jeninnet-cqrs schema export --assembly path/to/App.dll --format openapi --output contracts/openapi.json
jeninnet-cqrs schema export --assembly path/to/App.dll --format asyncapi --title "Orders" --api-version 2.0.0 --prefix orders --output contracts/asyncapi.json
jeninnet-cqrs schema check --assembly path/to/App.dll --baseline contracts/schema.json --json
jeninnet-cqrs schema check --assembly path/to/App.dll --format asyncapi --title "Orders" --api-version 2.0.0 --prefix orders --baseline contracts/asyncapi.json --json
jeninnet-cqrs new command --name CreateOrder --namespace MyApp.Features --dry-run
jeninnet-cqrs new endpoint --name CreateOrder --namespace MyApp.Features
jeninnet-cqrs dev --project samples/Jeninnet.CQRS.Sample.DevHost/Jeninnet.CQRS.Sample.DevHost.csproj
jeninnet-cqrs outbox list --assembly path/to/App.dll --tenant acme --json
jeninnet-cqrs outbox show out-1 --assembly path/to/App.dll
jeninnet-cqrs outbox replay out-1 --actor on-call --assembly path/to/App.dll
jeninnet-cqrs outbox purge --assembly path/to/App.dll --dry-run
jeninnet-cqrs outbox purge --assembly path/to/App.dll --confirm --actor on-call
jeninnet-cqrs dead-letter list --assembly path/to/App.dll --status failed
jeninnet-cqrs deferred reschedule def-1 --due 2030-01-01T00:00:00Z --assembly path/to/App.dll
jeninnet-cqrs saga show --state-type OrderSagaState --id saga-1 --assembly path/to/App.dll
```

## Application diagnostics

An application can expose runtime components without starting the host by implementing
`ICqrsApplicationDiagnostics` in the application assembly:

```csharp
public sealed class AppDiagnostics : ICqrsApplicationDiagnostics {
    public CqrsApplicationDescription Describe() => new(
        "Orders",
        [new CqrsDiagnosticHandler("PlaceOrderHandler", "PlaceOrder", "String", "command")],
        [new CqrsDiagnosticRoute("PlaceOrder", "local", ["PlaceOrderHandler"])],
        [new CqrsDiagnosticComponent("RabbitMq", "transport", "registered")],
        []);
}
```

The provider must be public, concrete, and have a public parameterless constructor. The CLI merges
its handlers, routes, components, and warnings into `doctor`, `describe`, and `describe-routing`.

## Admin operations

The admin commands need an application-provided store provider:

```csharp
public sealed class AppAdminStores : ICqrsAdminStoreProvider {
    public IOutboxAdminStore? Outbox => _provider.GetService<IOutboxAdminStore>();
    public IDeadLetterAdminStore? DeadLetters => _provider.GetService<IDeadLetterAdminStore>();
    public IDeferredAdminStore? Deferred => _provider.GetService<IDeferredAdminStore>();
    public ISagaAdminStore? Sagas => _provider.GetService<ISagaAdminStore>();
}
```

The provider must be public, concrete, and have a public parameterless constructor. Purge defaults to a
dry run and requires `--confirm` before deleting. Replay follows the store's idempotency contract.

## Schema governance

The `schema` commands generate a deterministic manifest and gate changes against a committed
baseline:

```bash
jeninnet-cqrs schema export --assembly path/to/App.dll --output contracts/schema.json
jeninnet-cqrs schema export --assembly path/to/App.dll --format json-schema --output contracts/messages.schema.json
jeninnet-cqrs schema export --assembly path/to/App.dll --format openapi --output contracts/openapi.json
jeninnet-cqrs schema export --assembly path/to/App.dll --format asyncapi --title "Orders" --api-version 2.0.0 --prefix orders --output contracts/asyncapi.json
jeninnet-cqrs schema check --assembly path/to/App.dll --baseline contracts/schema.json --json
jeninnet-cqrs schema check --assembly path/to/App.dll --format asyncapi --title "Orders" --api-version 2.0.0 --prefix orders --baseline contracts/asyncapi.json --json
```

- `export` defaults to the manifest format; `--format` accepts `manifest`, `json-schema`,
  `openapi`, or `asyncapi`.
- AsyncAPI uses commands/queries as `receive` operations on queue addresses and events as `send`
  operations on topic addresses. `--title`, `--api-version`, and `--prefix` control the document
  metadata and transport naming convention.
- `check` exits `0` for a compatible manifest or an unchanged AsyncAPI document and `1` for a
  breaking/drifted change.
- `--type OrderPlaced` narrows the export or check to one message.
- The report includes `compatible`, `breaking`, `compatibleChanges`, and `warnings`.
- The manifest has no timestamps, paths, or payloads and is byte-identical across runs.

See the [message schema registry](../guides/schema-registry.md) for the compatibility rules, AsyncAPI
export, and the ownership/review policy.

## JSON output

All `--json` commands include `schemaVersion: 1`. Fields are camelCase and stable within the preview.

## Safety

The read-only commands never start the application host. `check-env` prints environment variable
names only, never values. Transport and rider routes are runtime registrations, so the offline view
proves local handler routes only.

## Related packages

- [Jeninnet.CQRS](jeninnet-cqrs.md)
- [Jeninnet.CQRS.Testing](jeninnet-cqrs-testing.md)

## Links

- [Package index](../packages.md)
- [NuGet package](https://www.nuget.org/packages/Jeninnet.CQRS.Cli/)
- [Source](https://github.com/TarekNajem04/Jeninnet.CQRS/tree/main/src/Jeninnet.CQRS.Cli)
- [Package README](https://github.com/TarekNajem04/Jeninnet.CQRS/blob/main/src/Jeninnet.CQRS.Cli/README.md)
- [API reference](xref:Jeninnet.CQRS)
- [Release notes](../releases/v1.0.0-preview.3.md)
