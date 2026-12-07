# Jeninnet.CQRS.Caching

In-memory and distributed query caching for the Jeninnet CQRS pipeline. Only requests that
implement `ICacheable<TResponse>` are cached; everything else passes through unchanged.

## Install

```powershell
dotnet add package Jeninnet.CQRS.Caching --version 1.0.0-preview.2
```

## Quick start

```csharp
using Jeninnet.CQRS.Caching;
using Microsoft.Extensions.Caching.Memory;

// In-memory cache:
builder.Services.AddCqrsCachingBehavior();

// Or a host-provided distributed cache:
builder.Services.AddCqrsDistributedCaching(options => options.KeyPrefix = "orders:");
builder.Services.AddStackExchangeRedisCache(options =>
    options.Configuration = builder.Configuration.GetConnectionString("Redis"));

public sealed record GetProduct(int Id) : IQuery<Product>, ICacheable<Product> {
    public string CacheKey => $"product:{Id}";

    public MemoryCacheEntryOptions? CacheOptions => new() {
        AbsoluteExpirationRelativeToNow = TimeSpan.FromMinutes(5),
    };
}
```

The query handler runs only on a miss. The distributed behavior serializes the response through
the registered `IMessageSerializer` (JSON by default).

## Configuration

`DistributedCacheOptions`:

| Option | Type | Default | Effect |
|---|---|---|---|
| `KeyPrefix` | `string` | `cqrs:` | Prefix added to every cache key. |
| `FailureWindow` | `TimeSpan` | 30 seconds | Throttles repeated cache-failure warnings. |

## Behavior and limits

- Cache read, write, and serialization failures are treated as misses; the request still runs.
- Concurrent misses for one key are single-flighted in-process. This is not a cross-instance lock.
- A host that registers an `IDistributedCache` keeps it; otherwise a process-local memory cache is
  registered for single-instance development.
- Multi-tenancy composes a tenant-qualified key when `ITenantScopedKey` is registered.
- Cached values are immutable snapshots. Invalidate or version the key when the underlying data
  changes; the behavior does not observe writes.

## Links

- [Documentation](https://tareknajem04.github.io/Jeninnet.CQRS/packages/jeninnet-cqrs-caching.html)
- [Caching guide](https://tareknajem04.github.io/Jeninnet.CQRS/guides/caching.html)
- [API reference](https://tareknajem04.github.io/Jeninnet.CQRS/api/Jeninnet.CQRS.Caching.html)
- [NuGet package](https://www.nuget.org/packages/Jeninnet.CQRS.Caching/)
