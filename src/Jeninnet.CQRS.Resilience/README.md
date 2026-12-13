# Jeninnet.CQRS.Resilience

Retry, timeout, circuit-breaker, rate-limit, and per-key concurrency behaviors for the Jeninnet
CQRS pipeline.

## Install

```powershell
dotnet add package Jeninnet.CQRS.Resilience --version 1.0.0-preview.3
```

## Quick start

```csharp
using Jeninnet.CQRS.Resilience;
using Jeninnet.CQRS.Resilience.Extensions;

builder.Services.AddCqrsResilienceBehavior(new RetryBehaviorOptions {
    RetryCount = 3,
    BaseDelayMilliseconds = 200,
    EnableCircuitBreaker = true,
    TimeoutSeconds = 5,
});

builder.Services.AddCqrsRateLimiting(new RateLimitOptions {
    PermitLimit = 100,
    Window = TimeSpan.FromSeconds(1),
});

builder.Services.AddCqrsPartitionedConcurrency(new PartitionedConcurrencyOptions {
    ConcurrencyLimit = 1,
    WaitTimeout = TimeSpan.FromSeconds(5),
});
```

Configuration binding uses the sections `RetryBehaviorOptions`, `RateLimitOptions`, and
`PartitionedConcurrencyOptions`.

## Behavior and limits

- Retries use exponential back-off; handlers must be idempotent because a retry can repeat side
  effects.
- The circuit breaker, rate limiter, and partition registry are process-local and shared across
  dispatches. They are not distributed coordinators.
- Rate-limit and partition keys default to the request type. Set `KeySelector` to partition by a
  custom key; a custom selector boxes value-type requests.
- `PartitionedConcurrencyOptions.FailFastWhenBusy` rejects a busy partition with
  `PartitionBusyException` instead of waiting.
- Framework reach follows the core package: `net462;netstandard2.0;net10.0;net11.0`.

## Links

- [Documentation](https://tareknajem04.github.io/Jeninnet.CQRS/packages/jeninnet-cqrs-resilience.html)
- [Resilience guide](https://tareknajem04.github.io/Jeninnet.CQRS/guides/resilience.html)
- [API reference](https://tareknajem04.github.io/Jeninnet.CQRS/api/Jeninnet.CQRS.Resilience.html)
- [NuGet package](https://www.nuget.org/packages/Jeninnet.CQRS.Resilience/)
