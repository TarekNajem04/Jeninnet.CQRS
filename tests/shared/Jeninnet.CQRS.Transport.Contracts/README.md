# Jeninnet.CQRS.Transport.Contracts

`Jeninnet.CQRS.Transport.Contracts` contains the shared contract tests for message transport
adapters.

## Purpose

Jeninnet.CQRS supports multiple transport providers. A command/query/notification should behave the
same at the transport abstraction boundary regardless of whether the backing broker is RabbitMQ,
Kafka, AWS, MQTT, Azure Service Bus, SignalR, or HTTP. This project defines that shared
expectation.

## What This Project Contains

- Reusable contract tests for `IMessageTransport`/transport adapter behavior.
- Shared expectations for send/publish, message handling, headers/metadata propagation, and failure
  semantics where the abstraction promises them.

This project is linked by concrete transport test projects.

## What This Project Does Not Contain

- No broker/emulator setup.
- No provider-specific topology assertions.
- No production transport implementation.

## When To Change It

Change this project when behavior is required by every transport adapter. Keep provider-specific
behavior (for example SQS visibility timeout details or Kafka consumer-group semantics) in the
provider's own test project.

When adding a new transport provider:

1. Implement the provider under `src/Jeninnet.CQRS.Transport.<Provider>`.
2. Create `tests/Jeninnet.CQRS.Transport.<Provider>.Tests`.
3. Run these shared contracts against the provider.
4. Add provider-specific tests only for provider-specific behavior.

## Relationships

- Used by all `tests/Jeninnet.CQRS.Transport.*.Tests` projects.
- Protects the transport abstraction used by the core runtime and riders.
- Complements `tests/Jeninnet.CQRS.Transports.Tests` (shared infrastructure) and provider-specific
  integration tests.

## Quality Notes

- Keep the contract small but meaningful; do not encode provider accidents as required behavior.
- Prefer black-box assertions through the transport interface.
- When a contract changes, evaluate every provider adapter and its tests.
