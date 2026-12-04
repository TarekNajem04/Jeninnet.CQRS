# Jeninnet.CQRS.AspNetCore.Tests

`Jeninnet.CQRS.AspNetCore.Tests` verifies the ASP.NET Core adapter in
`Jeninnet.CQRS.AspNetCore`. This layer translates HTTP requests into CQRS messages and CQRS results
into HTTP responses; the tests protect that boundary.

## Purpose

ASP.NET Core integration is where application code meets the transport boundary of an HTTP API.
These tests ensure the adapter remains thin, predictable, and consistent with CQRS contracts, so
applications do not need custom glue code for common endpoint patterns.

## What This Project Covers

- Endpoint mapping/registration helpers for CQRS handlers.
- Request binding from HTTP inputs to command/query objects.
- Result translation to HTTP responses (including error/result mapping behavior exposed by the
  package).
- Integration behavior using ASP.NET Core test infrastructure (`Microsoft.AspNetCore.Mvc.Testing`).

## What This Project Does Not Cover

- Core broker/handler execution rules (covered by `Jeninnet.CQRS.Tests`).
- Transport broker adapters such as RabbitMQ/Kafka/AWS (covered by transport test projects).
- Domain-specific validation rules beyond the adapter's contract.

## How To Run

```powershell
dotnet test --project tests/Jeninnet.CQRS.AspNetCore.Tests/Jeninnet.CQRS.AspNetCore.Tests.csproj -c Release
```

## Relationships

- Test target: `src/Jeninnet.CQRS.AspNetCore`.
- Depends on the core CQRS runtime and ASP.NET Core test host packages.
- Provides confidence for samples and consumers that expose CQRS handlers over HTTP endpoints.

## Quality Notes

- Prefer end-to-end endpoint tests for observable HTTP behavior and focused unit tests for binding
  edge cases.
- When changing status-code or binding behavior, update tests and package documentation together.
- Keep tests independent of local machine state and external services.
