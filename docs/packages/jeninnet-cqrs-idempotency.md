# Jeninnet.CQRS.Idempotency

CQRS pipeline integration for the Jeninnet idempotency engine.

## When to use

- Use this package when your application needs the capability described by `Jeninnet.CQRS.Idempotency`.
- Do not add it before you need the capability; keep the composition small and explicit.

## Install

```powershell
dotnet add package Jeninnet.CQRS.Idempotency --version 1.0.0-preview.3
```

## Target frameworks

`net462;netstandard2.0;net10.0;net11.0`

## Dependencies

Package references:

- `Microsoft.Extensions.Caching.Memory`
- `System.Runtime.Caching`

## Package guide

﻿# Jeninnet.CQRS.Idempotency

Idempotent command handling for the Jeninnet CQRS pipeline. A command implements
`IIdempotentCommand<TResponse>` and supplies an `IdempotencyKey`; the behavior returns the stored
response for a repeated key instead of running the handler again.

```csharp
public sealed record PlaceOrder(string Key) : IIdempotentCommand<OrderId> {
    public string IdempotencyKey => Key;
}

builder.Services.AddCqrsIdempotencyBehavior(options => {
    options.WaitTimeout = TimeSpan.FromSeconds(30);
    options.LeaseTimeToLive = TimeSpan.FromSeconds(30);
});
```

## Execution lease (CQRS-40)

`IIdempotencyStore` exposes an explicit lease state machine:

- `TryAcquireAsync<TResponse>(key, owner, ttl)` → `Acquired`, `Busy(owner)`, or `Completed(response)`
- `RenewAsync(key, owner, ttl)` → extends an unexpired lease owned by `owner`
- `CompleteAsync(key, owner, response)` → stores the result only while `owner` still holds the lease
- `ReleaseAsync(key, owner)` → abandons a lease after a handler failure

`IdempotencyBehavior` leases the key before invoking the handler. Concurrent callers either wait
for the stored response (`WaitTimeout`, default 30 s, polling every 50 ms) or fail fast with
`ConcurrentExecutionException` when `FailFastWhenBusy` is set. Only one caller runs the handler;
everyone else returns that response.

### TTL and heartbeat policy

- `LeaseTimeToLive` (default 30 s) bounds how long a crashed owner can block a key. The next
  caller reclaims an expired lease atomically.
- `HeartbeatInterval` is **off by default**. When set (recommended: one third of the TTL), the
  behavior renews the lease in the background while the handler runs; a failed renewal stops the
  heartbeat and leaves the lease to expire.
- Without a heartbeat, keep `LeaseTimeToLive` above the handler's worst-case duration.
- Exactly-once holds while the owner completes inside the lease and the response write succeeds.
  A crash after a side effect but before completion is at-least-once: the lease expires and the
  next caller executes again. Document that boundary instead of pretending distributed exactly-once
  without a transactional resource.

### Atomicity requirement

`TryAcquireAsync` must be atomic per key. The in-memory store locks a per-key entry; the EF Core
store relies on a unique primary key plus an optimistic-concurrency token, which makes acquisition
atomic across processes sharing the database. A custom store must provide equivalent guarantees.

The in-memory store completes responses for the life of the process. Use the EF Core store when
idempotency must survive restarts.

## Related packages

- [Jeninnet.CQRS](../packages/jeninnet-cqrs.md)

## Links

- [Package index](../packages.md)
- [NuGet package](https://www.nuget.org/packages/Jeninnet.CQRS.Idempotency/)
- [Source](https://github.com/TarekNajem04/Jeninnet.CQRS/tree/main/src/Jeninnet.CQRS.Idempotency)
- [Package README](https://github.com/TarekNajem04/Jeninnet.CQRS/blob/main/src/Jeninnet.CQRS.Idempotency/README.md)
- [API reference](xref:Jeninnet.CQRS)
- [Release notes](../releases/v1.0.0-preview.2.md)
