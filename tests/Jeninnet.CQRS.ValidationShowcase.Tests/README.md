# Jeninnet.CQRS.ValidationShowcase.Tests

Certification tests for the Validation × CQRS showcase.

The fixture projects one `CreateOrderCommandValidator` descriptor into four outputs:

- the descriptor rule inventory;
- deterministic JSON Schema;
- deterministic client rules;
- ProblemDetails grouped by member path.

A normalized snapshot (`Snapshots/create-order.metadata.snapshot.json`) pins the four outputs. The
drift test mutates the descriptor and proves that the schema, client-rule, ProblemDetails, and
snapshot gates fail when the outputs stop agreeing.

## Run

```powershell
dotnet test tests/Jeninnet.CQRS.ValidationShowcase.Tests/Jeninnet.CQRS.ValidationShowcase.Tests.csproj -c Release
```

Update the snapshot only for an intentional contract change, then review the JSON diff before
committing it.

## Notes

- Nested-object and collection rules are exported to client rules as `serverOnly: true`; the
  browser-side runtime does not evaluate those rules, so the server remains authoritative.
- The JSON Schema export is the constraint source of truth. The real ASP.NET Core OpenAPI document
  is also certified for the supported per-member constraints through `Jeninnet.Validation.OpenApi`
  `1.0.0-preview.5`.
