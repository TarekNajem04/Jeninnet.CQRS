# Why is my handler not registered? Where does this message go?

Register the graph diagnostics after handlers and transports are configured:

```csharp
builder.Services.AddCqrsRoutingDiagnostics();
```

Then resolve `ICqrsRegistrationDiagnostics` or `ICqrsRoutingDiagnostics` from the host.

## Why is my handler not registered?

```csharp
var registration = provider.GetRequiredService<ICqrsRegistrationDiagnostics>();
var match = registration.Explain(typeof(PlaceOrderHandler));

Console.WriteLine(match.ToText());
```

The result reports:

- whether a matching registration exists;
- the message type, handler type, kind, lifetime, and order;
- whether the handler is an open generic;
- when missing, whether the candidate implements a CQRS contract and why no registration matched.

`registration.HandlersFor(typeof(PlaceOrder))` returns every handler registered for a message type.

The match carries a `Rule` value:

- `service-collection` — a matching registration was found.
- `generator:concrete-type` — abstract types are skipped.
- `generator:closed-type` — open generic types are skipped.
- `generator:top-level-type` — nested types are skipped.
- `generator:handler-interface-or-convention` — no CQRS contract was found.
- `generator:handler-interface` — a contract was found but no registration matched.

The generator is contract/convention based; there is no separate include/exclude list to report.

## Where does this message go?

```csharp
var routing = provider.GetRequiredService<ICqrsRoutingDiagnostics>();
var route = routing.ExplainRouting(typeof(PlaceOrder));

Console.WriteLine(route.ToText());
```

The result reports the status (`local`, `local-multiple`, or `unrouted`), destinations, the source
chain, skipped sources, and the reason. `DescribeTopology()` returns the whole graph with handlers,
routes, transport/serializer/outbox components, and outbox enrollment.

## Text and JSON

`CqrsHandlerRegistration`, `CqrsHandlerMatch`, `CqrsRouteExplanation`, and `CqrsTopologySummary`
are stable DTOs. Each has a `ToText()` method; `System.Text.Json` can serialize them directly.
Do not add payloads or connection strings to these DTOs.

## CLI parity

When the application's diagnostics provider also implements `ICqrsRoutingDiagnostics`, the
`jeninnet-cqrs describe-routing` command consumes that API directly. Application diagnostics routes
are merged for transport/rider destinations that are not in the service-collection graph. CLI JSON
includes `schemaVersion: 1`.

## Limits

- Diagnostics read the built service-collection graph; they do not start a transport or connect to a
  broker.
- A candidate rejected before registration is reported by the generator rule that applies to its
  type shape or contract; custom application registration filters are not visible in the snapshot.
- Transport/rider routes are reported only when the application adds them to its diagnostics
  description.
