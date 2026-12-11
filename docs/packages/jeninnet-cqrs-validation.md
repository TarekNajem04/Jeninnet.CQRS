# Jeninnet.CQRS.Validation

CQRS pipeline integration for the Jeninnet validation engine.

## When to use

- Use this package when your application needs the capability described by `Jeninnet.CQRS.Validation`.
- Do not add it before you need the capability; keep the composition small and explicit.

## Install

```powershell
dotnet add package Jeninnet.CQRS.Validation --version 1.0.0-preview.3
```

## Target frameworks

`net10.0;net11.0`

## Dependencies

Package references:

- `Jeninnet.Validation.Abstractions`

## Package guide

```csharp
using Jeninnet.CQRS.Validation.Extensions;
using Jeninnet.Validation;

builder.Services.AddCqrsValidationBehavior();
builder.Services.AddTransient<IValidator<CreateOrder>, CreateOrderValidator>();
```

`ValidationBehavior<TRequest, TResponse>` runs registered validators before the handler.

- Full validators (`IValidator<T>`) execute once through `ValidateAsync` (covers sync and async rules).
- Legacy `ISyncValidator<T>`-only and `IAsyncValidator<T>`-only registrations remain supported.
- When the same validator type is registered through multiple interfaces, execution is de-duplicated by concrete type.
- Default failure mode throws `ValidationException`; result mode maps failures through a configured result adapter.

## Metadata parity

Descriptor metadata can drive JSON Schema, client rules, and ProblemDetails as well as the
pipeline. The validation showcase certifies the four projections from one descriptor and pins the
result with a drift snapshot; see [Validation](../guides/validation.md#metadata-parity).

## Related packages

- [Jeninnet.CQRS](../packages/jeninnet-cqrs.md)

## Architecture decisions

- [ADR-0001](../adr/ADR-0001-validation-netstandard2.md)

## Links

- [Package index](../packages.md)
- [NuGet package](https://www.nuget.org/packages/Jeninnet.CQRS.Validation/)
- [Source](https://github.com/TarekNajem04/Jeninnet.CQRS/tree/main/src/Jeninnet.CQRS.Validation)
- [Package README](https://github.com/TarekNajem04/Jeninnet.CQRS/blob/main/src/Jeninnet.CQRS.Validation/README.md)
- [API reference](xref:Jeninnet.CQRS)
- [Release notes](../releases/v1.0.0-preview.2.md)
