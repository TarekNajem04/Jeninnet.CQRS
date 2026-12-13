# Jeninnet.CQRS.Sample.MovieManagement.Tests

End-to-end checks for the MovieManagement Blazor sample: creating movies with translations,
validation failures, translated reads, actor and language management, and poster scanning.

```powershell
dotnet test tests/Jeninnet.CQRS.Sample.MovieManagement.Tests/Jeninnet.CQRS.Sample.MovieManagement.Tests.csproj -c Release
```

The tests run on `net10.0` and `net11.0` without external services.
