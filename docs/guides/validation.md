# Validation

## Problem

Reject invalid commands/queries before the handler runs, and return a result shape that matches the application's API contract.

## Packages

- `Jeninnet.CQRS.Validation` (pipeline integration)
- Optional result adapter for result mode: `Jeninnet.CQRS.Results.ErrorOr`,
  `Jeninnet.CQRS.Results.FluentResults`, or
  `Jeninnet.CQRS.Results.CSharpFunctionalExtensions`
- Optional: `Jeninnet.CQRS.FluentValidation`

## Minimal setup

```powershell
dotnet add package Jeninnet.CQRS.Validation --version 1.0.0-preview.2

# Optional: only when the handler/API boundary uses a result type.
dotnet add package Jeninnet.CQRS.Results.ErrorOr --version 1.0.0-preview.2
```

Register validation and validators in DI. The validation behavior runs in the pipeline. The default
failure mode throws `Jeninnet.Validation.ValidationException`; add a result adapter only when you
want result-mode failures.

## Verification

- Send an invalid request and confirm the handler is not executed.
- Confirm the response is the configured failure shape: the adapter result, or a mapped
  `ValidationException` in throw mode.
- Send a valid request and confirm normal handler execution.

## Limits and notes

- Validation packages are framework-blocked to `net10.0;net11.0` as documented by ADRs.
- The adapter is optional and must match the result type when result mode is enabled.
- Validation is a boundary concern; domain invariants still belong in the domain.
- `ValidationBehavior` executes each unique validator once. Full `IValidator<T>` validators run through the async path; legacy sync-only/async-only registrations remain supported.
- The `Jeninnet.Validation.OpenApi` `1.0.0-preview.5` transformer projects supported per-member constraints (required, min/max length, email, exclusive bounds, and collection sizes) into the generated document. The JSON Schema export remains the authoritative full contract; the showcase's OpenAPI document covers endpoint discovery and the mapped constraints.

## Runnable showcase

The repository includes a runnable showcase at `samples/Jeninnet.CQRS.Sample.ValidationShowcase`.
It demonstrates CQRS validation behavior, nested/collection errors, async cancellation, localized
messages, ProblemDetails mapping, OpenAPI, JSON Schema, and client-rules export.

## Metadata parity

The showcase derives four projections from `CreateOrderCommandDescriptorProvider`:

| Projection | API | Contract |
|---|---|---|
| Rule inventory | `IValidationDescriptor` | kinds, error codes, parameters |
| JSON Schema | `ValidationSchemaWriter.WriteToString` | required, minLength, format, exclusiveMinimum, minItems |
| Client rules | `ClientRulesWriter.WriteToString` | top-level rules, codes, parameters, `serverOnly` |
| ProblemDetails | `ToProblemErrors` | member paths and messages |

The validator reports nested paths such as `Address.Street` and indexed paths such as
`Lines[0].Sku`. The certification normalizes indexes to `Lines[].Sku` before comparing the four
projections.

`tests/Jeninnet.CQRS.ValidationShowcase.Tests` pins the normalized result in a snapshot. The same
fixture mutates the descriptor and proves that the schema, client-rule, ProblemDetails, and
snapshot gates fail when the outputs drift. Use the same pattern when a validator owns a public
contract:

1. Build the descriptor once.
2. Export JSON Schema and client rules from that descriptor.
3. Project validation errors to ProblemDetails from representative invalid requests.
4. Compare normalized member paths, rule kinds, error codes, and parameters before committing the
   snapshot.

Nested-object and collection rules are marked `serverOnly: true` in client rules. The browser
runtime does not evaluate them, so the server remains authoritative; JSON Schema still carries
their constraints.


## Links

- [Jeninnet.CQRS.Validation](../packages/jeninnet-cqrs-validation.md)
- [ErrorOr adapter](../packages/jeninnet-cqrs-results-erroror.md)
- [FluentResults adapter](../packages/jeninnet-cqrs-results-fluentresults.md)
- [CSharpFunctionalExtensions adapter](../packages/jeninnet-cqrs-results-csharpfunctionalextensions.md)
- [FluentValidation adapter](../packages/jeninnet-cqrs-fluentvalidation.md)
