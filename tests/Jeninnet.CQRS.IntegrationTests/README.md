# Jeninnet.CQRS.IntegrationTests

Integration tests for source-generated registration and the deferred-envelope registry. They prove
that the generated `AddCqrs()` graph matches the discovered handlers and that recovery can rebuild
deferred commands without runtime assembly scanning.

```powershell
dotnet test tests/Jeninnet.CQRS.IntegrationTests/Jeninnet.CQRS.IntegrationTests.csproj -c Release
```

These tests are the bridge between the compile-time generator and the runtime broker; no external
service is required.
