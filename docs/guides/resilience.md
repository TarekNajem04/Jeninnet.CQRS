# Resilience

## Problem

Handle transient failures without hiding permanent faults or creating unbounded retries.

## Package

- `Jeninnet.CQRS.Resilience`

## Typical setup

```powershell
dotnet add package Jeninnet.CQRS.Resilience --version 1.0.0-preview.2
```

Configure retry/circuit-breaker/rate-limiting/concurrency policies through the package options and pipeline registration.

## Verification

- Simulate a transient failure and confirm the configured retry policy is applied.
- Simulate repeated failures and confirm the circuit breaker/rate limiter behavior.
- Confirm cancellation tokens are honored.

## Limits and notes

- Retries require idempotent operations.
- Timeouts and retries can multiply load; set bounds.
- Resilience around transports is different from resilience around handlers; configure the right layer.

## Links

- [Jeninnet.CQRS.Resilience](../packages/jeninnet-cqrs-resilience.md)
- [Idempotency](idempotency.md)
