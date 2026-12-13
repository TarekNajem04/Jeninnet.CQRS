# Jeninnet.CQRS.Transport.PostgreSql.Tests

Contract and unit tests for the PostgreSQL queue transport: enqueue/dequeue, row leases,
visibility timeouts, poison/dead-letter handling, cancellation, serialization, and options
validation.

```powershell
dotnet test tests/Jeninnet.CQRS.Transport.PostgreSql.Tests/Jeninnet.CQRS.Transport.PostgreSql.Tests.csproj -c Release
```

Integration tests use PostgreSQL. Set `CQRS_POSTGRESQL_CONNECTION` or start PostgreSQL using your usual container tooling; without it the suite reports inconclusive skips.
