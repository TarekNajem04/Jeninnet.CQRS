# Jeninnet.CQRS.Sample.ValidationShowcase

A focused sample that demonstrates CQRS validation behavior with `Jeninnet.Validation` validators.

## What it shows

- Invalid command is rejected before the handler runs.
- Valid command executes the handler once.
- A full `IValidator<T>` registered through multiple contracts executes once (no duplicate execution).
- Async-only validators run through the async path.

## Run

```powershell
dotnet run --project samples/Jeninnet.CQRS.Sample.ValidationShowcase/Jeninnet.CQRS.Sample.ValidationShowcase.csproj -c Release
```

## Notes

This is a scaffold for the CQRS-100 showcase. It will be expanded to cover the full validation integration surface (generated/fluent rules, localization, ProblemDetails/result mapping, OpenAPI/JSON schema/client rules, and AOT smoke) as the validation integration tasks progress.
