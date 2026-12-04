# Multi-tenancy

## Problem

One application instance serves multiple tenants, and tenant data/messages must not cross boundaries.

## Packages

- `Jeninnet.CQRS` (multi-tenancy abstractions)
- EF Core stores (`Jeninnet.CQRS.Idempotency.EntityFrameworkCore`) for tenant-scoped durable records where supported.

## Typical setup

Register a tenant resolver and ensure tenant context flows through dispatch and store operations.

## Verification

- Store records for two tenants with the same business key.
- Confirm reads/leases/updates are isolated.
- Confirm background workers operate in the correct tenant scope.

## Limits and notes

- "No tenant" usually means global/single-tenant mode; be explicit.
- Tenant isolation is a correctness boundary; test it with adversarial cases.
- Transport headers/metadata must preserve tenant identity where required.

## Links

- [Core package](../packages/jeninnet-cqrs.md)
- [EF Core durable stores](../packages/jeninnet-cqrs-idempotency-entityframeworkcore.md)
