# Jeninnet.CQRS.Transport.AzureServiceBus.Tests

`Jeninnet.CQRS.Transport.AzureServiceBus.Tests` verifies the `Jeninnet.CQRS.Transport.AzureServiceBus` transport adapter.

## Purpose

Transport adapters connect the CQRS runtime to external messaging infrastructure. This project
ensures the Jeninnet.CQRS.Transport.AzureServiceBus adapter behaves according to the shared transport contract and preserves the
delivery semantics expected by Jeninnet.CQRS.

## What This Project Covers

- Shared transport contract conformance (send/publish/consume behavior as defined by the shared
  transport contracts).
- Jeninnet.CQRS.Transport.AzureServiceBus-specific adapter behavior and configuration.
- Azure Service Bus-specific send/publish topology, settlement behavior, and adapter configuration.
- Failure and edge-case handling that is observable through the transport abstraction.

## What This Project Does Not Cover

- Core in-memory broker behavior (covered by `Jeninnet.CQRS.Tests` / `Jeninnet.CQRS.Transports.Tests`).
- Other broker providers.
- Business-domain handler correctness.

## How To Run

```powershell
dotnet test --project tests/Jeninnet.CQRS.Transport.AzureServiceBus.Tests/Jeninnet.CQRS.Transport.AzureServiceBus.Tests.csproj -c Release
```

Docker/emulator-dependent scenarios may be reported as inconclusive when the Azure Service Bus emulator or Docker is unavailable.

## Relationships

- Test target: `src/Jeninnet.CQRS.Transport.AzureServiceBus`.
- Reuses shared transport contracts from `tests/shared/Jeninnet.CQRS.Transport.Contracts`.
- Complements `tests/Jeninnet.CQRS.Transports.Tests`, which validates shared transport
  infrastructure independent of a concrete broker.

## Quality Notes

- Keep broker-specific assertions separate from shared contract assertions.
- Use unique names/queues/topics and clean up resources when the environment provides them.
- Make integration dependencies explicit; never let an unavailable environment look like a product
  regression.
