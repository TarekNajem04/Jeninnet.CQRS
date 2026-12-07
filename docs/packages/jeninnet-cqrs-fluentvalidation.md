# Jeninnet.CQRS.FluentValidation

FluentValidation 12 adapter for the Jeninnet CQRS validation pipeline.

## When to use

- Use this package when your application needs the capability described by `Jeninnet.CQRS.FluentValidation`.
- Do not add it before you need the capability; keep the composition small and explicit.

## Install

```powershell
dotnet add package Jeninnet.CQRS.FluentValidation --version 1.0.0-preview.2
```

## Target frameworks

`net10.0;net11.0`

## Dependencies

Package references:

- `FluentValidation`

## Package guide

### Registration

```csharp
using FluentValidation;
using Jeninnet.CQRS.FluentValidation.Extensions;

builder.Services.AddCqrsFluentValidationBehavior();
builder.Services.AddTransient<IValidator<CreateOrder>, CreateOrderValidator>();
```

Register validators manually or with `AddValidatorsFromAssemblyContaining<T>()` from
`FluentValidation.DependencyInjectionExtensions`. The adapter itself only depends on
`FluentValidation`.

### Validator

```csharp
public sealed record CreateOrder(string Sku, int Quantity) : ICommand<Guid>;

public sealed class CreateOrderValidator : AbstractValidator<CreateOrder> {
    public CreateOrderValidator() {
        RuleFor(request => request.Sku).NotEmpty();
        RuleFor(request => request.Quantity).GreaterThan(0);
    }
}
```

### Behavior and limits

- All registered validators for the request type run; failures are collected and thrown together.
- The exception is `FluentValidation.ValidationException`, not the `Jeninnet.Validation`
  exception. Map it in the host when the API needs `ProblemDetails`.
- The behavior is pipeline middleware; domain invariants still belong in the domain.
- Framework-blocked to `net10.0;net11.0` by ADR-0003; no `netstandard2.0` asset.

## Related packages

- [Jeninnet.CQRS](../packages/jeninnet-cqrs.md)

## Architecture decisions

- [ADR-0003](../adr/ADR-0003-fluentvalidation-netstandard2.md)

## Links

- [Package index](../packages.md)
- [NuGet package](https://www.nuget.org/packages/Jeninnet.CQRS.FluentValidation/)
- [Source](https://github.com/TarekNajem04/Jeninnet.CQRS/tree/main/src/Jeninnet.CQRS.FluentValidation)
- [Package README](https://github.com/TarekNajem04/Jeninnet.CQRS/blob/main/src/Jeninnet.CQRS.FluentValidation/README.md)
- [API reference](xref:Jeninnet.CQRS.FluentValidation.Extensions)
- [Release notes](../releases/v1.0.0-preview.2.md)
