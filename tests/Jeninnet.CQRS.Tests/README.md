# Jeninnet.CQRS.Tests

The main behavioral suite for the CQRS runtime. It covers dispatch and pipeline ordering,
validation, transactions, idempotency, caching, resilience, notifications, batch dispatch,
streaming, request/response, tenancy, outbox and inbox stores, deferred delivery, scheduling,
retention, dead letters, health checks, diagnostics, tracing, and the test kit.

```powershell
dotnet test tests/Jeninnet.CQRS.Tests/Jeninnet.CQRS.Tests.csproj -c Release
```

The suite is self-contained. Container-backed transport and database suites live in their own
projects; this project proves the runtime contract without a broker.
