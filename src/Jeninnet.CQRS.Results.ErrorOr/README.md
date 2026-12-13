# Jeninnet.CQRS.Results.ErrorOr

`ErrorOr<T>` result adapter for the Jeninnet CQRS validation pipeline. Validation failures become
`ErrorOr<T>` values instead of exceptions, and the handler never runs for an invalid request.

## Install

```powershell
dotnet add package Jeninnet.CQRS.Results.ErrorOr --version 1.0.0-preview.3
```

## Use it

```csharp
builder.Services.AddCqrsValidationBehavior(options =>
    options.UseErrorOrResultAdapter<CreateOrderResult>());
```

Each validation failure becomes one `Error.Validation`; the code, message, member, severity, and
error-code metadata follow `ValidationErrorFormatter` in `Jeninnet.CQRS.Validation`. Choose this
adapter when the caller needs structured validation errors without exceptions.

## Limits

- The response type must be `ErrorOr<T>`.
- Result mode is a pipeline contract change; keep one failure strategy per host.
- Domain invariants still belong in the domain; this adapter only projects boundary validation.

## Links

- [Validation guide](https://github.com/TarekNajem04/Jeninnet.CQRS/blob/main/docs/guides/validation.md)
- [Package page](https://github.com/TarekNajem04/Jeninnet.CQRS/blob/main/docs/packages/jeninnet-cqrs-results-erroror.md)
