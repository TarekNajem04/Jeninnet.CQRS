# Jeninnet.CQRS.Results.FluentResults

FluentResults result adapter for the Jeninnet CQRS validation pipeline.

## When to use

- Use this package when handlers or validation should surface failures through this result library.
- Do not use it if your application does not use this result type; pick the adapter that matches your boundary contract.

## Install

```powershell
dotnet add package Jeninnet.CQRS.Results.FluentResults --version 1.0.0-preview.3
```

## Target frameworks

`net10.0;net11.0`

## Dependencies

Package references:

- `FluentResults`

## Package guide

﻿# Jeninnet.CQRS.Results.FluentResults

FluentResults result adapter for the Jeninnet CQRS validation pipeline:
validation failures become failed `Result<T>` values instead of
`ValidationException`s, and the handler never runs.

```csharp
services.AddCqrsValidationBehavior(options => options.UseFluentResultsAdapter<string>());
```

One `Error` per failure; the message plus member/severity/code metadata follow
`ValidationErrorFormatter` in `Jeninnet.CQRS.Validation`.

## Related packages

- [Jeninnet.CQRS.Validation](../packages/jeninnet-cqrs-validation.md)
- [Jeninnet.CQRS](../packages/jeninnet-cqrs.md)

## Architecture decisions

- [ADR-0002](../adr/ADR-0002-results-netstandard2.md)

## Links

- [Package index](../packages.md)
- [NuGet package](https://www.nuget.org/packages/Jeninnet.CQRS.Results.FluentResults/)
- [Source](https://github.com/TarekNajem04/Jeninnet.CQRS/tree/main/src/Jeninnet.CQRS.Results.FluentResults)
- [Package README](https://github.com/TarekNajem04/Jeninnet.CQRS/blob/main/src/Jeninnet.CQRS.Results.FluentResults/README.md)
- [API reference](xref:Jeninnet.CQRS)
- [Release notes](../releases/v1.0.0-preview.2.md)
