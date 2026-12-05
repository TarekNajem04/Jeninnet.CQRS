# Diagnose configuration before startup

## Problem

A missing serializer, duplicate handler, invalid option, or unsupported transport/store combination
should be a readable report before the first request, not a timeout.

## Enable validation

```csharp
builder.Services.AddCqrs();
builder.Services.AddCqrsMessageSerialization();
// handlers, stores, transports
builder.Services.ValidateCqrs(options => {
    options.RunOnStartup = true;
    options.FailOnStartup = builder.Environment.IsDevelopment();
});
```

`ValidateCqrs()` captures the current registrations; call it last. In Production the default is to log
errors and continue; set `FailOnStartup = true` to fail fast.

For a report without startup logging:

```csharp
var report = provider.BuildCqrsConfigurationReport();
Console.WriteLine(report.ToText());
```

## Report contents

- Required `ICqrsBroker`, command dispatcher, and query dispatcher.
- Discovered, duplicate, and open-generic handlers.
- Handler resolvability through the container.
- `IValidateOptions<T>` failures with the option type.
- Transport/outbox/deferred serialization combinations.
- Actionable `Fix:` text for every error.

All text is redacted through `CqrsConfigurationRedaction`; secrets, tokens, passwords, and
connection-string fragments become `***`.

## Ten common failures

1. `CFG001` — no `ICqrsBroker`. Call `AddCqrs()`/`AddCqrsByReflection()`.
2. `CFG002`/`CFG003` — missing command/query dispatcher. Use the core registration path.
3. `CFG010` — transport or outbox without `IMessageSerializer`.
4. `CFG032` — two handlers for one command/query. Keep one.
5. `CFG034`/`CFG035` — a handler cannot be resolved; fix its constructor dependencies.
6. `CFG040` — an options validator failed; the option type and message are in the finding.
7. `CFG041` — options could not be created; check the options registration.
8. `CFG021` — deferred delivery without a serializer.
9. `CFG030` — no handlers discovered; check the registration order and assembly.
10. `CFG033` — an open-generic handler was registered without closing it.

## CLI

```bash
jeninnet-cqrs check-env --assembly path/to/App.dll
jeninnet-cqrs check-env --assembly path/to/App.dll --json
```

`check-env` prints the application diagnostics, configuration report, environment names only, and
exits `1` when the configuration is invalid.

## Health checks

```csharp
builder.Services.AddCqrsConfigurationHealthCheck();
```

The check is healthy when the report has no errors, unhealthy otherwise, and carries finding counts
in `Data`.

## Limits

- No network probe or schema migration is performed by default.
- The handler graph comes from the service-collection snapshot; custom registration filters must be
  diagnosed in the application registration code.
- Startup validation logs and optionally throws; it never mutates configuration.
