# Jeninnet.CQRS.Cli

Developer diagnostics CLI for Jeninnet CQRS applications.

## When to use

- Use it to inspect an application assembly without starting the host.
- Use it in CI for stable `--json` diagnostics.
- Do not reference it from production runtime projects.

## Install

```powershell
dotnet tool install --global Jeninnet.CQRS.Cli
```

## Target frameworks

`net10.0`

## Dependencies

Project references:

- `Jeninnet.CQRS`

## Package guide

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

## Safety

The read-only commands never start the application host. `check-env` prints environment variable
names only, never values. Transport and rider routes are runtime registrations, so the offline view
proves local handler routes only.

## Related packages

- [Jeninnet.CQRS](jeninnet-cqrs.md)
- [Jeninnet.CQRS.Testing](jeninnet-cqrs-testing.md)

## Links

- [Package index](../packages.md)
- [Source](https://github.com/TarekNajem04/Jeninnet.CQRS/tree/main/src/Jeninnet.CQRS.Cli)
- [Package README](https://github.com/TarekNajem04/Jeninnet.CQRS/blob/main/src/Jeninnet.CQRS.Cli/README.md)
- [API reference](xref:Jeninnet.CQRS)
- [Release notes](../releases/v1.0.0-preview.2.md)
