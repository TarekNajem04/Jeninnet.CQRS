# Jeninnet.CQRS.Results.CSharpFunctionalExtensions

CSharpFunctionalExtensions result adapter for the Jeninnet CQRS validation pipeline.

## When to use

- Use this package when handlers or validation should surface failures through this result library.
- Do not use it if your application does not use this result type; pick the adapter that matches your boundary contract.

## Install

```powershell
dotnet add package Jeninnet.CQRS.Results.CSharpFunctionalExtensions --version 1.0.0-preview.3
```

## Target frameworks

`net10.0;net11.0`

## Dependencies

Package references:

- `CSharpFunctionalExtensions`

## Package guide

CSharpFunctionalExtensions result adapter for the Jeninnet CQRS validation
pipeline: validation failures become failed `Result<T>` values instead of
`ValidationException`s, and the handler never runs.

```csharp
services.AddCqrsValidationBehavior(
    options => options.UseCSharpFunctionalExtensionsResultAdapter<string>());
```

`Result<T>` carries a single string error, so every validation error is joined
with `ValidationErrorFormatter` (member, severity, message, and code preserved
textually). Custom state and message parameters are not representable; choose
the ErrorOr or FluentResults adapter when structured metadata matters.

## Related packages

- [Jeninnet.CQRS.Validation](../packages/jeninnet-cqrs-validation.md)
- [Jeninnet.CQRS](../packages/jeninnet-cqrs.md)

## Architecture decisions

- [ADR-0002](../adr/ADR-0002-results-netstandard2.md)

## Links

- [Package index](../packages.md)
- [NuGet package](https://www.nuget.org/packages/Jeninnet.CQRS.Results.CSharpFunctionalExtensions/)
- [Source](https://github.com/TarekNajem04/Jeninnet.CQRS/tree/main/src/Jeninnet.CQRS.Results.CSharpFunctionalExtensions)
- [Package README](https://github.com/TarekNajem04/Jeninnet.CQRS/blob/main/src/Jeninnet.CQRS.Results.CSharpFunctionalExtensions/README.md)
- [API reference](xref:Jeninnet.CQRS)
- [Release notes](../releases/v1.0.0-preview.2.md)
