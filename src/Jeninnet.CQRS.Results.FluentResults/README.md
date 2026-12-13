# Jeninnet.CQRS.Results.FluentResults

`FluentResults` result adapter for the Jeninnet CQRS validation pipeline. Validation failures become
failed `Result<T>` values instead of exceptions, and the handler never runs for an invalid request.

## Install

```powershell
dotnet add package Jeninnet.CQRS.Results.FluentResults --version 1.0.0-preview.3
```

## Use it

```csharp
builder.Services.AddCqrsValidationBehavior(options =>
    options.UseFluentResultsAdapter<CreateOrderResult>());
```

Each validation failure becomes one `Error`; the message and member/severity/code metadata follow
`ValidationErrorFormatter` in `Jeninnet.CQRS.Validation`. Choose this adapter when the application
already uses FluentResults for result composition.

## Limits

- The response type must be `Result<T>`.
- Keep one validation failure strategy per host.
- Domain invariants still belong in the domain.

## Links

- [Validation guide](https://github.com/TarekNajem04/Jeninnet.CQRS/blob/main/docs/guides/validation.md)
- [Package page](https://github.com/TarekNajem04/Jeninnet.CQRS/blob/main/docs/packages/jeninnet-cqrs-results-fluentresults.md)
