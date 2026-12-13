# Jeninnet.CQRS.Transport.SqlServer.Tests

Contract and unit tests for the SQL Server/Azure SQL queue transport: enqueue/dequeue, row
leases, visibility timeouts, poison/dead-letter handling, cancellation, serialization, and options
validation.

```powershell
dotnet test tests/Jeninnet.CQRS.Transport.SqlServer.Tests/Jeninnet.CQRS.Transport.SqlServer.Tests.csproj -c Release
```

Integration tests use SQL Server. Set `CQRS_SQLSERVER_CONNECTION` or start SQL Server using your usual container tooling; without it the suite reports inconclusive skips.
