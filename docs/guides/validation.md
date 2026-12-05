# Validation

## Problem

Reject invalid commands/queries before the handler runs, and return a result shape that matches the application's API contract.

## Packages

- `Jeninnet.CQRS.Validation` (pipeline integration)
- One result adapter: `Jeninnet.CQRS.Results.ErrorOr`, `Jeninnet.CQRS.Results.FluentResults`, or `Jeninnet.CQRS.Results.CSharpFunctionalExtensions`
- Optional: `Jeninnet.CQRS.FluentValidation`

## Minimal setup

```powershell
dotnet add package Jeninnet.CQRS.Validation --version 1.0.0-preview.2
dotnet add package Jeninnet.CQRS.Results.ErrorOr --version 1.0.0-preview.2
```

Register validation and validators in DI. The validation behavior runs in the pipeline and short-circuits invalid requests using the configured adapter.

## Verification

- Send an invalid request and confirm the handler is not executed.
- Confirm the response is the adapter's failure shape (not an unhandled exception).
- Send a valid request and confirm normal handler execution.

## Limits and notes

- Validation packages are framework-blocked to `net10.0;net11.0` as documented by ADRs.
- The adapter must match the result type used by the handler/application boundary.
- Validation is a boundary concern; domain invariants still belong in the domain.
- `ValidationBehavior` executes each unique validator once. Full `IValidator<T>` validators run through the async path; legacy sync-only/async-only registrations remain supported.

## Runnable showcase

The repository includes a runnable showcase at `samples/Jeninnet.CQRS.Sample.ValidationShowcase`.
It demonstrates CQRS validation behavior, nested/collection errors, async cancellation, localized
messages, ProblemDetails mapping, OpenAPI, JSON Schema, and client-rules export.

## Links

- [Jeninnet.CQRS.Validation](../packages/jeninnet-cqrs-validation.md)
- [ErrorOr adapter](../packages/jeninnet-cqrs-results-erroror.md)
- [FluentResults adapter](../packages/jeninnet-cqrs-results-fluentresults.md)
- [CSharpFunctionalExtensions adapter](../packages/jeninnet-cqrs-results-csharpfunctionalextensions.md)
- [FluentValidation adapter](../packages/jeninnet-cqrs-fluentvalidation.md)
