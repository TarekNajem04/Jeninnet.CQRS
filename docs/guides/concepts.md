# Concepts

This page describes the core model of Jeninnet.CQRS. It is intentionally practical: each concept maps to a package and a place in code.

## Messages

- **Command**: a request to change state. Commands are dispatched through the broker to a handler.
- **Query**: a request for data. Queries should not mutate state.
- **Notification/Event**: a fact that something happened. Notifications can be published to multiple handlers.

Message contracts live in `Jeninnet.CQRS.Contracts` (`ICommand`, `IQuery`, `INotification` and related contracts).

## Broker and dispatch

The broker is the runtime entry point. It resolves the matching handler, runs pipeline behaviors, and returns the handler result.

Typical flow:

1. Application code calls the broker/dispatcher.
2. Pipeline behaviors run (logging, validation, caching, resilience, idempotency, etc.).
3. The handler executes.
4. The result is returned (or a notification is published).

## Handlers

Handlers contain use-case logic. A handler should be focused on one message type and one application action. Keep transport, persistence, and UI concerns at the edges.

## Pipeline behaviors

Pipeline behaviors wrap handler execution. They are the right place for cross-cutting concerns:

- validation
- retries/timeouts/circuit breaking
- caching
- idempotency
- transactions
- telemetry

Behaviors should be explicit and ordered intentionally.

## Durability

For real systems, "sent" and "handled" are different events. Jeninnet.CQRS provides durable primitives:

- **Outbox**: store outgoing messages with business state, then publish reliably.
- **Inbox/idempotency**: detect duplicates and protect handlers from replay.
- **Deferred/scheduled delivery**: persist messages for future execution.
- **Dead letters**: keep failed messages inspectable and replayable.

EF Core implementations are provided by `Jeninnet.CQRS.Idempotency.EntityFrameworkCore`.

## Transports

Transports move envelopes between processes/brokers (RabbitMQ, Kafka, AWS, Azure Service Bus, MQTT, HTTP, SignalR). The transport abstraction keeps handler code independent from broker-specific APIs.

## Sagas

Sagas coordinate long-running workflows across multiple messages. A saga owns state transitions and emits follow-up commands/notifications. Use `Jeninnet.CQRS.Sagas` for runtime behavior and `Jeninnet.CQRS.Sagas.EntityFrameworkCore` for durable saga state.

## Result/validation integration

Validation and result adapters integrate domain/application failures with handler return types. Use `Jeninnet.CQRS.Validation` plus the adapter matching your result library.

## Observability

`Jeninnet.CQRS.Diagnostics` exposes telemetry hooks/metrics. `Jeninnet.CQRS.HealthChecks` exposes health checks for broker/store/backlog conditions.

## Testing

Use `Jeninnet.CQRS.Testing` to assert what was dispatched/published without coupling tests to infrastructure. For transport or store providers, use the shared contract tests and provider-specific integration tests.
