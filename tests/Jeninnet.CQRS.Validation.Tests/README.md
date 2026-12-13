# Jeninnet.CQRS.Validation.Tests

Behavioral tests for the validation pipeline. They cover validator discovery and de-duplication,
sync and async rules, cancellation, failure strategies, result adapters, handler short-circuiting,
and the contract between the CQRS behavior and the Jeninnet validation engine.

```powershell
dotnet test tests/Jeninnet.CQRS.Validation.Tests/Jeninnet.CQRS.Validation.Tests.csproj -c Release
```

The suite uses the published `Jeninnet.Validation` packages and needs no external service.
