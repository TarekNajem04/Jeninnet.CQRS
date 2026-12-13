# Jeninnet.CQRS.FluentValidation

FluentValidation 12 adapter for the Jeninnet CQRS pipeline. It resolves every
`IValidator<TRequest>` for the dispatched request, runs them before the handler, and throws
`FluentValidation.ValidationException` when any rule fails.

## Install

```powershell
dotnet add package Jeninnet.CQRS.FluentValidation --version 1.0.0-preview.3
```

## Quick start

```csharp
using FluentValidation;
using Jeninnet.CQRS.FluentValidation.Extensions;

builder.Services.AddCqrsFluentValidationBehavior();
builder.Services.AddTransient<IValidator<CreateOrder>, CreateOrderValidator>();

public sealed record CreateOrder(string Sku, int Quantity) : ICommand<Guid>;

public sealed class CreateOrderValidator : AbstractValidator<CreateOrder> {
    public CreateOrderValidator() {
        RuleFor(request => request.Sku).NotEmpty();
        RuleFor(request => request.Quantity).GreaterThan(0);
    }
}
```

Register validators manually or with `AddValidatorsFromAssemblyContaining<T>()` from
`FluentValidation.DependencyInjectionExtensions`. The adapter itself only depends on
`FluentValidation`.

## Behavior and limits

- All registered validators for the request type run; failures are collected and thrown together.
- The exception is `FluentValidation.ValidationException`, not the `Jeninnet.Validation`
  exception. Map it in the host when the API needs `ProblemDetails`.
- The behavior is pipeline middleware; it does not replace domain invariants or the Jeninnet
  validation engine.
- Framework-blocked to `net10.0;net11.0` by ADR-0003; no `netstandard2.0` asset.

## Links

- [Documentation](https://tareknajem04.github.io/Jeninnet.CQRS/packages/jeninnet-cqrs-fluentvalidation.html)
- [Validation guide](https://tareknajem04.github.io/Jeninnet.CQRS/guides/validation.html)
- [API reference](https://tareknajem04.github.io/Jeninnet.CQRS/api/Jeninnet.CQRS.FluentValidation.html)
- [NuGet package](https://www.nuget.org/packages/Jeninnet.CQRS.FluentValidation/)
