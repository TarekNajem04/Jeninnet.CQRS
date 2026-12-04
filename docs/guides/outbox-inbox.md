# Outbox and Inbox

## Problem

Publishing messages inside a business transaction can lose messages or publish messages that should have been rolled back. Consuming messages can also deliver duplicates.

## Packages

- `Jeninnet.CQRS` (outbox/inbox abstractions and runtime pieces)
- `Jeninnet.CQRS.Idempotency.EntityFrameworkCore` (durable EF Core stores)

## Pattern

- **Outbox**: write outgoing notifications/messages to durable storage in the same unit of work as business state, then relay them.
- **Inbox**: record processed message IDs so duplicate deliveries do not execute the handler again.

## Verification

- Force a failure after business commit and confirm the outbox relay publishes later.
- Force a duplicate delivery and confirm inbox/idempotency suppresses duplicate handling.
- Confirm dead-letter behavior for messages that exceed retry limits.

## Limits and notes

- Outbox delivery is at-least-once unless the whole chain is exactly-once by design.
- Schema/migrations must match package expectations.
- Multi-tenant deployments must scope keys and queries by tenant.

## Links

- [Core package](../packages/jeninnet-cqrs.md)
- [EF Core durable stores](../packages/jeninnet-cqrs-idempotency-entityframeworkcore.md)
- [Troubleshooting](troubleshooting.md)
