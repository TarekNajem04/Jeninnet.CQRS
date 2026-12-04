# Jeninnet.CQRS.Transports.Tests

`Jeninnet.CQRS.Transports.Tests` verifies the shared transport infrastructure that is common to
multiple broker adapters.

## Purpose

Transport-specific projects should focus on provider behavior. This project protects the common
rules they all depend on: envelope handling, endpoint configuration, receive filters, riders, and
the in-memory transport baseline.

## What This Project Covers

- In-memory transport behavior.
- Endpoint configuration and receive pipeline behavior.
- Receive filter pipeline semantics.
- Rider/worker infrastructure used by transport integrations.
- Shared transport abstractions that are independent of AWS/Kafka/RabbitMQ/etc.

## What This Project Does Not Cover

- Real broker integrations (covered by `Jeninnet.CQRS.Transport.*.Tests`).
- Core command/query dispatch outside transport concerns.
- Provider SDK-specific failure modes.

## How To Run

```powershell
dotnet test --project tests/Jeninnet.CQRS.Transports.Tests/Jeninnet.CQRS.Transports.Tests.csproj -c Release
```

## Relationships

- Test target: shared transport infrastructure in `src/Jeninnet.CQRS` and transport support code.
- Complements provider-specific transport tests.
- Reuses/aligns with shared transport contract expectations from `tests/shared/Jeninnet.CQRS.Transport.Contracts`.

## Quality Notes

- Put provider-neutral transport rules here first.
- Keep tests fast and infrastructure-free where possible.
- When a provider test exposes a generic transport rule, move the rule coverage here.
