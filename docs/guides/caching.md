# Caching

## Problem

Avoid repeating expensive query work when the same request can be served from a known result.

## Package

- `Jeninnet.CQRS.Caching`

## Typical setup

```powershell
dotnet add package Jeninnet.CQRS.Caching --version 1.0.0-preview.2
```

Register caching services/behaviors and mark or configure cacheable queries according to the package API.

## Verification

- Execute the same query twice.
- Confirm the handler executes once (or the backing source is called once).
- Confirm cache invalidation/expiry behavior with a controlled clock/TTL in tests.

## Limits and notes

- Cache only deterministic reads. Do not cache commands.
- Define cache key and invalidation rules explicitly; stale data is a correctness issue.
- Distributed caching introduces serialization and consistency tradeoffs.

## Links

- [Jeninnet.CQRS.Caching](../packages/jeninnet-cqrs-caching.md)
- [Diagnostics](../packages/jeninnet-cqrs-diagnostics.md)
