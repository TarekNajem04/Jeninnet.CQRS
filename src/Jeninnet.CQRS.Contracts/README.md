# Jeninnet.CQRS.Contracts

Zero-dependency message contracts for producers and consumers that do not reference the CQRS
runtime. Targets: `netstandard2.0`, `net10.0`, and `net11.0`; no package references.

```csharp
using Jeninnet.CQRS;
using Jeninnet.CQRS.Interfaces;

public sealed record CreateOrder(string Id) : ICommand;
public sealed record GetOrder(string Id) : IQuery<OrderView>;
public sealed record OrderPlaced(string Id) : INotification;

[MessageVersion(2)]
public sealed record OrderShipped(string Id) : IEvent;
```

The package contains `ICommand`, `ICommand<T>`, `IQuery<T>`, `IStreamQuery<T>`, `INotification`,
`IEvent`, `Unit`, `[MessageVersion]`, and the `MessageHeaders` constants. Handler and dispatcher
interfaces stay in `Jeninnet.CQRS`; they are behavioral contracts that need DI and are covered by
`ADR-0009`.

## Versioning

`[MessageVersion(n)]` declares the current shape. When an old payload must be converted before the
handler sees it, register an `IMessageUpcaster` in the runtime:

```csharp
builder.Services.AddCqrsUpcaster<OrderV1ToV2>();
```

A missing link fails with `UnknownMessageVersionException`; it is never silently dropped. See the
message-upcasting guide for the chain, JSON shape, and replay procedure.

## Schema metadata

`[MessageSchemaOwner("orders-team")]` records the team that reviews changes to a message. The
`Jeninnet.CQRS.Schema` namespace contains the deterministic `MessageSchemaManifest`,
`MessageSchema`, and `MessageSchemaProperty` models emitted by the schema CLI.

See the [message schema registry](https://github.com/TarekNajem04/Jeninnet.CQRS/blob/main/docs/guides/schema-registry.md)
for the manifest, compatibility rules, JSON Schema/OpenAPI export, and CI gate.

## Migration

`Jeninnet.CQRS` references this package and forwards the moved types, so existing source and
compiled consumers keep resolving `Jeninnet.CQRS.Interfaces.*` and `Jeninnet.CQRS.Unit` without a
namespace change. Add a direct reference to `Jeninnet.CQRS.Contracts` only when a producer or
consumer repository should avoid the core runtime.
