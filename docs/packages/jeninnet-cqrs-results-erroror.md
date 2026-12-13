# Jeninnet.CQRS.Results.ErrorOr

ErrorOr result adapter for the Jeninnet CQRS validation pipeline.

## When to use

- Use this package when handlers or validation should surface failures through this result library.
- Do not use it if your application does not use this result type; pick the adapter that matches your boundary contract.

## Install

```powershell
dotnet add package Jeninnet.CQRS.Results.ErrorOr --version 1.0.0-preview.3
```

## Target frameworks

`net10.0;net11.0`

## Dependencies

Package references:

- `ErrorOr`

## Package guide

`ErrorOr<T>` result adapter for the Jeninnet CQRS validation pipeline. Validation failures become
`ErrorOr<T>` values instead of exceptions, and the handler never runs for an invalid request.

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

## Related packages

- [Jeninnet.CQRS.Validation](../packages/jeninnet-cqrs-validation.md)
- [Jeninnet.CQRS](../packages/jeninnet-cqrs.md)

## Architecture decisions

- [ADR-0002](../adr/ADR-0002-results-netstandard2.md)

## Links

- [Package index](../packages.md)
- [NuGet package](https://www.nuget.org/packages/Jeninnet.CQRS.Results.ErrorOr/)
- [Source](https://github.com/TarekNajem04/Jeninnet.CQRS/tree/main/src/Jeninnet.CQRS.Results.ErrorOr)
- [Package README](https://github.com/TarekNajem04/Jeninnet.CQRS/blob/main/src/Jeninnet.CQRS.Results.ErrorOr/README.md)
- [API reference](xref:Jeninnet.CQRS)
- [Release notes](../releases/v1.0.0-preview.3.md)
