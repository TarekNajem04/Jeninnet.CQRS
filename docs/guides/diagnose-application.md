# Diagnose a CQRS application

The `Jeninnet.CQRS.Cli` tool inspects a built application assembly without starting the host.

```bash
dotnet tool install --global Jeninnet.CQRS.Cli
jeninnet-cqrs doctor --assembly path/to/App.dll
```

## Five common failures

### 1. Handler not discovered

```bash
jeninnet-cqrs describe-handlers PlaceOrder --assembly path/to/App.dll
```

The tool lists candidate types and whether they implement a CQRS handler contract. A message type
is not a handler; the handler must implement `ICommandHandler<TCommand, TResult>` (or the matching
query/notification contract) and be registered by the application's registration path.

### 2. Duplicate single handler

`doctor` reports a message with more than one command/query handler. The runtime resolves one and
silently ignores the others; keep one handler per command/query.

### 3. Message looks unrouted

```bash
jeninnet-cqrs describe-routing PlaceOrder --assembly path/to/App.dll --explain
```

The offline view proves local handler routes. Transport and rider routes are configured while the
host is built, so the tool reports that limitation instead of guessing.

### 4. Generated code looks wrong

```bash
jeninnet-cqrs codegen preview handler --assembly path/to/App.dll
jeninnet-cqrs codegen preview endpoint --assembly path/to/App.dll
```

The preview prints the registration or endpoint lines implied by the discovered contracts. It never
writes files.

### 5. Environment looks wrong

```bash
jeninnet-cqrs check-env --json
```

Prints the runtime, OS, working directory, assembly existence, and the names of
`JENINNET_CQRS_*` environment variables. Values are never printed. With `--assembly`, it also loads
the application diagnostics provider and fails when a reported component is `missing` or `error`.
Assembly loading is bounded by `--timeout` (default 30 seconds).

## Application-provided diagnostics

The assembly can implement `ICqrsApplicationDiagnostics` to expose runtime components without
starting the host:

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

The provider must be public, concrete, and have a public parameterless constructor. The CLI uses it
for `doctor` component statuses, `describe` handler/components, and `describe-routing` routes.

## Durable-store operations

The CLI can host the outbox, dead-letter, deferred, and saga commands when the application provides
an `ICqrsAdminStoreProvider`:

```bash
jeninnet-cqrs outbox list --assembly path/to/App.dll --tenant acme
jeninnet-cqrs outbox purge --assembly path/to/App.dll --dry-run
jeninnet-cqrs outbox purge --assembly path/to/App.dll --confirm --actor on-call
jeninnet-cqrs dead-letter replay dead-1 --assembly path/to/App.dll
jeninnet-cqrs deferred reschedule def-1 --due 2030-01-01T00:00:00Z --assembly path/to/App.dll
jeninnet-cqrs saga show --state-type OrderSagaState --id saga-1 --assembly path/to/App.dll
jeninnet-cqrs saga mark-terminal --state-type OrderSagaState --id saga-1 --assembly path/to/App.dll
```

Purge is a dry run by default. Replay requires an idempotent handler because it is at-least-once.
`saga mark-terminal` executes the machine's first declared terminate action; it fails when the
machine declares none instead of writing an invented state.

## CI usage

All commands support `--json` with stable camelCase fields. `doctor` exits `1` when it finds an error
(duplicate single handler or assembly load failure) and `0` otherwise. Usage errors exit `2`.

## Trust boundary

The tool loads the supplied assembly with `Assembly.LoadFrom`. Only inspect builds you trust; loading
an assembly can execute module initializers.

## Limits

- It does not start the host, connect to a broker, or validate credentials.
- It cannot see runtime transport/rider routes.
- It is a diagnostics aid, not a replacement for integration tests.
