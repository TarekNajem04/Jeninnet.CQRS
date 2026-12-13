# Jeninnet.CQRS.Generators

Compile-time CQRS registration and endpoint metadata source generators for `Jeninnet.CQRS`.

## When to use

- Use this package when you want compile-time handler registration and AOT-friendly discovery.
- Use it with `Jeninnet.CQRS.AspNetCore` when endpoint metadata must be generated without runtime
  endpoint discovery or reflection.
- Do not use it as a runtime dispatch package by itself; it complements `Jeninnet.CQRS`.

## Install

```powershell
dotnet add package Jeninnet.CQRS.Generators --version 1.0.0-preview.3
```

## Target frameworks

`netstandard2.0` (Roslyn analyzer asset).

## Dependencies

Package references:

- `Microsoft.CodeAnalysis.CSharp`
- `Microsoft.CodeAnalysis.Analyzers`

## Package guide

`CqrsRegistrationGenerator` emits `AddCqrs()` and the deferred-envelope registry from the discovered
handlers and commands. No runtime assembly scanning is required.

`CqrsEndpointGenerator` emits `Map` extension methods for classes decorated with
`Jeninnet.CQRS.AspNetCore.CqrsEndpointAttribute`. The generated methods call the existing
minimal-API helpers and attach route, OpenAPI, authorization, tenant, and idempotency metadata.

```csharp
[CqrsEndpoint(typeof(PlaceOrder), "POST", "/orders", Tag = "Orders")]
public static partial class PlaceOrderEndpoint {
}

app.PlaceOrderEndpoint.Map(app);
```

Reference this package as an analyzer (`OutputItemType="Analyzer"` for project references). The
generated code is reflection-free.

Open generic types are skipped because their type arguments are unresolved at generation time.
Register an open generic pipeline behavior explicitly:

```csharp
services.AddTransient(typeof(IPipelineBehavior<,>), typeof(TimingBehavior<,>));
```

Nullable reference result types (`IQuery<T?>`, `ICommand<T?>`) keep their annotation in the
generated registrations, so `AddCqrs()` registers them without the CS8631 nullability mismatch.

## Related packages

- [Jeninnet.CQRS](../packages/jeninnet-cqrs.md)
- [Jeninnet.CQRS.AspNetCore](../packages/jeninnet-cqrs-aspnetcore.md)

## Links

- [Package index](../packages.md)
- [NuGet package](https://www.nuget.org/packages/Jeninnet.CQRS.Generators/)
- [Source](https://github.com/TarekNajem04/Jeninnet.CQRS/tree/main/src/Jeninnet.CQRS.Generators)
- [Package README](https://github.com/TarekNajem04/Jeninnet.CQRS/blob/main/src/Jeninnet.CQRS.Generators/README.md)
- [API reference](xref:Jeninnet.CQRS.Generators)
- [Release notes](../releases/v1.0.0-preview.3.md)
