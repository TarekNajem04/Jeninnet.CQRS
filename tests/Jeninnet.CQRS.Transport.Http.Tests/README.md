# Jeninnet.CQRS.Transport.Http.Tests

`Jeninnet.CQRS.Transport.Http.Tests` verifies the `Jeninnet.CQRS.Transport.Http` transport adapter.

## Purpose

Transport adapters connect the CQRS runtime to external messaging infrastructure. This project
ensures the Jeninnet.CQRS.Transport.Http adapter behaves according to the shared transport contract and preserves the
delivery semantics expected by Jeninnet.CQRS.

## What This Project Covers

- Shared transport contract conformance (send/publish/consume behavior as defined by the shared
  transport contracts).
- Jeninnet.CQRS.Transport.Http-specific adapter behavior and configuration.
- HTTP request/response mapping, endpoint routing, headers/auth propagation, and HTTP-specific failure translation.
- Failure and edge-case handling that is observable through the transport abstraction.

## What This Project Does Not Cover

- Core in-memory broker behavior (covered by `Jeninnet.CQRS.Tests` / `Jeninnet.CQRS.Transports.Tests`).
- Other broker providers.
- Business-domain handler correctness.

## How To Run

```powershell
dotnet test --project tests/Jeninnet.CQRS.Transport.Http.Tests/Jeninnet.CQRS.Transport.Http.Tests.csproj -c Release
```

These tests are designed to run without external broker infrastructure; they use HTTP test hosting patterns where appropriate.

## Relationships

- Test target: `src/Jeninnet.CQRS.Transport.Http`.
- Reuses shared transport contracts from `tests/shared/Jeninnet.CQRS.Transport.Contracts`.
- Complements `tests/Jeninnet.CQRS.Transports.Tests`, which validates shared transport
  infrastructure independent of a concrete broker.

## Quality Notes

- Keep broker-specific assertions separate from shared contract assertions.
- Use unique names/queues/topics and clean up resources when the environment provides them.
- Make integration dependencies explicit; never let an unavailable environment look like a product
  regression.
