# Jeninnet.CQRS.Caching

CQRS pipeline integration for the Jeninnet caching engine.

## When to use

- Use this package when your application needs the capability described by `Jeninnet.CQRS.Caching`.
- Do not add it before you need the capability; keep the composition small and explicit.

## Install

```powershell
dotnet add package Jeninnet.CQRS.Caching --version 1.0.0-preview.2
```

## Target frameworks

`net462;netstandard2.0;net10.0;net11.0`

## Dependencies

Package references:

- `Microsoft.Extensions.Caching.Memory`
- `System.Runtime.Caching`

## Package guide

### In-memory cache

```csharp
builder.Services.AddCqrsCachingBehavior();
```

### Distributed cache

```csharp
builder.Services.AddCqrsDistributedCaching(options => options.KeyPrefix = "orders:");
builder.Services.AddStackExchangeRedisCache(options =>
    options.Configuration = builder.Configuration.GetConnectionString("Redis"));
```

The distributed behavior uses the registered `IDistributedCache` and `IMessageSerializer` (JSON by
default). A host that registers no distributed cache gets a process-local memory cache for
single-instance development.

### Cacheable request

```csharp
public sealed record GetProduct(int Id) : IQuery<Product>, ICacheable<Product> {
    public string CacheKey => $"product:{Id}";

    public MemoryCacheEntryOptions? CacheOptions => new() {
        AbsoluteExpirationRelativeToNow = TimeSpan.FromMinutes(5),
    };
}
```

Only `ICacheable<TResponse>` requests are cached. The handler runs on a miss; cache read, write,
and serialization failures are treated as misses.

### Configuration

`DistributedCacheOptions`:

| Option | Type | Default | Effect |
|---|---|---|---|
| `KeyPrefix` | `string` | `cqrs:` | Prefix added to every cache key. |
| `FailureWindow` | `TimeSpan` | 30 seconds | Throttles repeated cache-failure warnings. |

### Limits

- Concurrent misses for one key are single-flighted in-process, not across instances.
- Multi-tenancy composes a tenant-qualified key when `ITenantScopedKey` is registered.
- Cached values are snapshots. Invalidate or version the key when the source data changes; the
  behavior does not observe writes.

## Related packages

- [Jeninnet.CQRS](../packages/jeninnet-cqrs.md)

## Links

- [Package index](../packages.md)
- [NuGet package](https://www.nuget.org/packages/Jeninnet.CQRS.Caching/)
- [Source](https://github.com/TarekNajem04/Jeninnet.CQRS/tree/main/src/Jeninnet.CQRS.Caching)
- [Package README](https://github.com/TarekNajem04/Jeninnet.CQRS/blob/main/src/Jeninnet.CQRS.Caching/README.md)
- [API reference](xref:Jeninnet.CQRS.Caching)
- [Release notes](../releases/v1.0.0-preview.2.md)
