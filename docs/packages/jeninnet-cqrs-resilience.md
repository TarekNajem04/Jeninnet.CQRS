# Jeninnet.CQRS.Resilience

CQRS pipeline integration for the Jeninnet resilience engine.

## When to use

- Use this package when your application needs the capability described by `Jeninnet.CQRS.Resilience`.
- Do not add it before you need the capability; keep the composition small and explicit.

## Install

```powershell
dotnet add package Jeninnet.CQRS.Resilience --version 1.0.0-preview.2
```

## Target frameworks

`net462;netstandard2.0;net10.0;net11.0`

## Dependencies

Package references:

- `System.Threading.RateLimiting`

## Package guide

### Retry and timeout

```csharp
using Jeninnet.CQRS.Resilience;
using Jeninnet.CQRS.Resilience.Extensions;

builder.Services.AddCqrsResilienceBehavior(new RetryBehaviorOptions {
    RetryCount = 3,
    BaseDelayMilliseconds = 200,
    EnableCircuitBreaker = true,
    TimeoutSeconds = 5,
});
```

### Rate limiting

```csharp
builder.Services.AddCqrsRateLimiting(new RateLimitOptions {
    PermitLimit = 100,
    Window = TimeSpan.FromSeconds(1),
});
```

### Per-key concurrency

```csharp
builder.Services.AddCqrsPartitionedConcurrency(new PartitionedConcurrencyOptions {
    ConcurrencyLimit = 1,
    WaitTimeout = TimeSpan.FromSeconds(5),
});
```

Configuration binding uses the sections `RetryBehaviorOptions`, `RateLimitOptions`, and
`PartitionedConcurrencyOptions`.

### Behavior and limits

- Retries use exponential back-off; handlers must be idempotent because a retry can repeat side
  effects.
- The circuit breaker, rate limiter, and partition registry are process-local and shared across
  dispatches. They are not distributed coordinators.
- Rate-limit and partition keys default to the request type. Set `KeySelector` to partition by a
  custom key; a custom selector boxes value-type requests.
- `PartitionedConcurrencyOptions.FailFastWhenBusy` rejects a busy partition with
  `PartitionBusyException` instead of waiting.
- Framework reach follows the core package: `net462;netstandard2.0;net10.0;net11.0`.

## Related packages

- [Jeninnet.CQRS](../packages/jeninnet-cqrs.md)

## Links

- [Package index](../packages.md)
- [NuGet package](https://www.nuget.org/packages/Jeninnet.CQRS.Resilience/)
- [Source](https://github.com/TarekNajem04/Jeninnet.CQRS/tree/main/src/Jeninnet.CQRS.Resilience)
- [Package README](https://github.com/TarekNajem04/Jeninnet.CQRS/blob/main/src/Jeninnet.CQRS.Resilience/README.md)
- [API reference](xref:Jeninnet.CQRS.Resilience)
- [Release notes](../releases/v1.0.0-preview.2.md)
