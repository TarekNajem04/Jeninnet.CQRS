# Jeninnet.CQRS.Cli

Developer diagnostics CLI for Jeninnet CQRS applications. The tool is not a runtime dependency.

## Install

```bash
dotnet tool install --global Jeninnet.CQRS.Cli
```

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

- `doctor`, `describe`, `describe-handlers`, `describe-routing`, and `codegen preview` are read-only.
- `check-env` prints environment variable names, never values.
- The tool loads the supplied assembly with `Assembly.LoadFrom`; only point it at builds you trust.

Transport and rider routes are runtime registrations. The offline diagnostics can prove local
handler routes, but they cannot see routes that are configured while building the host.
