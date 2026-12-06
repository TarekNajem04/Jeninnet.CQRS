# Jeninnet.CQRS.Validation

Validation pipeline behavior for Jeninnet.CQRS.

## Purpose

`ValidationBehavior<TRequest, TResponse>` runs registered validators before the handler. Invalid requests are short-circuited according to the configured failure strategy.

## Validator contract

- Full validators (`IValidator<T>`) are executed once through `ValidateAsync`. This covers synchronous and asynchronous rules and avoids running the same validator twice.
- Validators registered only as `ISyncValidator<T>` are executed through the legacy synchronous path.
- Validators registered only as `IAsyncValidator<T>` are executed through the legacy asynchronous path.
- When the same validator type is registered through multiple interfaces, the behavior de-duplicates by concrete validator type.

## Registration

```csharp
builder.Services.AddCqrsValidationBehavior();
```

Register validators in DI using the contracts provided by `Jeninnet.Validation` (generated or hand-written).

## Failure handling

- Default: throw `ValidationException` with collected validation errors.
- Result mode: configure `CqrsValidationOptions` with a result adapter package so failures are mapped to the handler response type.

## Notes

- Validation is a boundary concern; domain invariants still belong in the domain.
- The behavior preserves validation error member names, codes, and severity as reported by validators.
- Descriptor metadata can also drive JSON Schema, client rules, and ProblemDetails. The validation showcase certifies the four projections from one descriptor and pins the result with a drift snapshot.
