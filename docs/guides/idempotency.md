# Idempotency

## Problem

The same command/request may be delivered more than once. The system must not apply the side effect more than once for the same idempotency key.

## Packages

- `Jeninnet.CQRS.Idempotency` (abstractions/behavior)
- `Jeninnet.CQRS.Idempotency.EntityFrameworkCore` (durable store)

## Typical setup

```powershell
dotnet add package Jeninnet.CQRS.Idempotency --version 1.0.0-preview.2
dotnet add package Jeninnet.CQRS.Idempotency.EntityFrameworkCore --version 1.0.0-preview.2
```

Register the idempotency behavior and a store. For durable scenarios use the EF Core store and apply the documented schema.

## Verification

- Dispatch the same command with the same idempotency key twice.
- Confirm the side effect happens once.
- Confirm the stored response/behavior matches your chosen policy.

## Limits and notes

- Idempotency keys must be stable and business-meaningful.
- A crash after side effect but before completion may still be at-least-once; design handlers accordingly.
  See [ADR-0017](../adr/ADR-0017-at-least-once-delivery.md).
- EF Core store uses framework-specific package versions (`net10.0;net11.0`) as documented.

## Links

- [Jeninnet.CQRS.Idempotency](../packages/jeninnet-cqrs-idempotency.md)
- [Jeninnet.CQRS.Idempotency.EntityFrameworkCore](../packages/jeninnet-cqrs-idempotency-entityframeworkcore.md)
- [ADR-0004](../adr/ADR-0004-efcore-netstandard2.md)
- [ADR-0017 at-least-once delivery](../adr/ADR-0017-at-least-once-delivery.md)
