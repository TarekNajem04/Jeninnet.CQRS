# Jeninnet.CQRS.Sample.ValidationShowcase

A focused sample that demonstrates CQRS validation behavior with `Jeninnet.Validation` validators.

## What it shows

- Invalid command is rejected before the handler runs (handler execution count stays zero).
- Nested object and collection validation errors are returned.
- A full `IValidator<T>` registered through multiple contracts executes once (no duplicate execution).
- Async validation path runs and observes cancellation.
- Valid command executes the handler once.
- Localized validation message changes by culture (English/Arabic).

## Run

```powershell
dotnet run --project samples/Jeninnet.CQRS.Sample.ValidationShowcase/Jeninnet.CQRS.Sample.ValidationShowcase.csproj -c Release --framework net10.0
```

## Notes

This sample is a focused validation-integration showcase. It does not yet cover OpenAPI/JSON Schema/client-rules metadata export or a NativeAOT publish gate; those require additional Validation packages and a dedicated host.
