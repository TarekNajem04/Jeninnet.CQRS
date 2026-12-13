# Jeninnet.CQRS.Generators

Compile-time CQRS registration and endpoint metadata source generators for `Jeninnet.CQRS`.

## Generators

- `CqrsRegistrationGenerator` emits `AddCqrs()` and the deferred-envelope registry from the
  discovered handlers and commands. No runtime assembly scanning is required.
- `CqrsEndpointGenerator` emits `Map` extension methods for classes decorated with
  `Jeninnet.CQRS.AspNetCore.CqrsEndpointAttribute`. The generated methods call the existing
  minimal-API helpers and attach route, OpenAPI, authorization, tenant, and idempotency metadata.

```csharp
[CqrsEndpoint(typeof(PlaceOrder), "POST", "/orders", Tag = "Orders")]
public static partial class PlaceOrderEndpoint {
}

app.PlaceOrderEndpoint.Map(app);
```

Reference this package as an analyzer (`OutputItemType="Analyzer"` for project references). The
generated code is reflection-free and participates in NativeAOT trimming.

## Open generic behaviors

`AddCqrs()` skips open generic types because their type arguments are unresolved at generation
time. Register an open generic pipeline behavior explicitly:

```csharp
services.AddTransient(typeof(IPipelineBehavior<,>), typeof(TimingBehavior<,>));
```

## Nullable result types

`IQuery<T?>`, `ICommand<T?>`, and the matching handlers keep the nullable reference annotation in
the generated registrations, so `AddCqrs()` registers them without the CS8631 nullability mismatch.
The generator treats the annotated result type as a distinct contract; no reflection fallback is
required.

## Target frameworks

`netstandard2.0` (Roslyn analyzer asset).
