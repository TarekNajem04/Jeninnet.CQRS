# Jeninnet.CQRS.Results.CSharpFunctionalExtensions

CSharpFunctionalExtensions result adapter for the Jeninnet CQRS validation pipeline. Validation
failures become failed `Result<T>` values instead of exceptions, and the handler never runs for an
invalid request.

## Install

```powershell
dotnet add package Jeninnet.CQRS.Results.CSharpFunctionalExtensions --version 1.0.0-preview.3
```

## Use it

```csharp
builder.Services.AddCqrsValidationBehavior(options =>
    options.UseCSharpFunctionalExtensionsResultAdapter<CreateOrderResult>());
```

`Result<T>` carries a single string error, so every validation error is joined with
`ValidationErrorFormatter` (member, severity, message, and code preserved textually). Choose the
ErrorOr or FluentResults adapter when structured per-member metadata matters.

## Limits

- The response type must be `Result<T>`.
- Custom state and message parameters are not representable in the single string error.
- Keep one validation failure strategy per host.

## Links

- [Validation guide](https://github.com/TarekNajem04/Jeninnet.CQRS/blob/main/docs/guides/validation.md)
- [Package page](https://github.com/TarekNajem04/Jeninnet.CQRS/blob/main/docs/packages/jeninnet-cqrs-results-csharpfunctionalextensions.md)
