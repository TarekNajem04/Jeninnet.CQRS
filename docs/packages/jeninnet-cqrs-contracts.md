# Jeninnet.CQRS.Contracts

Zero-dependency message contracts for Jeninnet CQRS producers and consumers.

## When to use

- Use this package when you want message contracts without taking a dependency on the CQRS runtime.
- Do not use it when you need dispatch, pipeline behaviors, or runtime registration; use `Jeninnet.CQRS` for that.

## Install

```powershell
dotnet add package Jeninnet.CQRS.Contracts --version 1.0.0-preview.3
```

## Target frameworks

`netstandard2.0;net10.0;net11.0`

## Dependencies

Package references:

- No external package dependencies declared in the project file (besides shared build/analyzer configuration).

## Package guide

Zero-dependency message contracts for producers and consumers that do not reference the CQRS
runtime. Target: `netstandard2.0`; no package references.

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

## Schema metadata

`[MessageSchemaOwner("orders-team")]` records the team that reviews changes to a message. The
`Jeninnet.CQRS.Schema` namespace contains the deterministic `MessageSchemaManifest`,
`MessageSchema`, and `MessageSchemaProperty` models emitted by the schema CLI.

See the [message schema registry](../guides/schema-registry.md)
for the manifest, compatibility rules, JSON Schema/OpenAPI export, and CI gate.

## Migration

`Jeninnet.CQRS` references this package and forwards the moved types, so existing source and
compiled consumers keep resolving `Jeninnet.CQRS.Interfaces.*` and `Jeninnet.CQRS.Unit` without a
namespace change. Add a direct reference to `Jeninnet.CQRS.Contracts` only when a producer or
consumer repository should avoid the core runtime.

## Related packages

- None.

## Architecture decisions

- [ADR-0009](../adr/ADR-0009-handler-contracts-stay-in-core.md)

## Links

- [Package index](../packages.md)
- [NuGet package](https://www.nuget.org/packages/Jeninnet.CQRS.Contracts/)
- [Source](https://github.com/TarekNajem04/Jeninnet.CQRS/tree/main/src/Jeninnet.CQRS.Contracts)
- [Package README](https://github.com/TarekNajem04/Jeninnet.CQRS/blob/main/src/Jeninnet.CQRS.Contracts/README.md)
- [API reference](xref:Jeninnet.CQRS)
- [Release notes](../releases/v1.0.0-preview.2.md)
