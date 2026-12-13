# Jeninnet.CQRS.Sample.ValidationShowcase

A runnable Validation × CQRS showcase for `Jeninnet.CQRS`.

It demonstrates:
- invalid command rejection with nested/collection paths
- CQRS validation behavior (handler not called on invalid input)
- async validation + cancellation
- one-time validation/handler execution on valid input
- localized validation message (EN/AR)
- ProblemDetails HTTP response for validation failures
- OpenAPI document generation (`/openapi/v1.json`)
- JSON Schema export (`/schema/create-order`)
- Client rules export (`/client-rules/create-order`)
- descriptor-to-schema/client-rules/ProblemDetails parity certified by a drift snapshot

## Metadata parity

The descriptor describes `Address` as a nested object and `Lines` as a collection. JSON Schema and
client rules are exported from the same descriptor, and the ProblemDetails member paths are
normalized before comparison. The certification fixture is
`tests/Jeninnet.CQRS.ValidationShowcase.Tests`.

Nested and collection rules are marked `serverOnly: true` in client rules; the browser runtime does
not evaluate them, so the server remains authoritative. The JSON Schema export is the authoritative
constraint contract. `Jeninnet.Validation.OpenApi` `1.0.0-preview.5` also projects supported
per-member constraints into the generated OpenAPI document, and the showcase asserts `minLength`,
`format: email`, `exclusiveMinimum`, and `minItems` against `/openapi/v1.json`.

## Run

```bash
dotnet run --project samples/Jeninnet.CQRS.Sample.ValidationShowcase/Jeninnet.CQRS.Sample.ValidationShowcase.csproj -c Release --framework net10.0 --no-launch-profile
```

The sample starts a local web app, performs in-process smoke checks, prints verification lines, and exits.
`--no-launch-profile` keeps the smoke independent of IDE launch settings and their environment profile.

## AOT smoke

```bash
dotnet publish samples/Jeninnet.CQRS.Sample.ValidationShowcase/Jeninnet.CQRS.Sample.ValidationShowcase.csproj -c Release -f net10.0 -r win-x64 /p:PublishAot=true /p:SelfContained=true /p:TargetFrameworks=net10.0 -o artifacts/aot-showcase
```

The publish completes (exit 0). Remaining AOT/trim warnings come from CQRS core areas that are not part of this sample's registration path and from `Jeninnet.Validation.AspNetCore` (documented as reflection-dependent). The sample itself uses source-generated CQRS registration and JSON source generation.

## References

- `../../src/Jeninnet.CQRS/Jeninnet.CQRS.csproj`
- `../../src/Jeninnet.CQRS.Validation/Jeninnet.CQRS.Validation.csproj`
- `Jeninnet.Validation.AspNetCore`
- `Jeninnet.Validation.ClientRules`
- `Jeninnet.Validation.JsonSchema`
- `Jeninnet.Validation.OpenApi`
