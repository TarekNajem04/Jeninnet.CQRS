# Jeninnet.CQRS.HealthChecks

CQRS pipeline integration for Microsoft.Extensions.Diagnostics.HealthChecks.

## When to use

- Use this package when your application needs the capability described by `Jeninnet.CQRS.HealthChecks`.
- Do not add it before you need the capability; keep the composition small and explicit.

## Install

```powershell
dotnet add package Jeninnet.CQRS.HealthChecks --version 1.0.0-preview.2
```

## Target frameworks

`net462;netstandard2.0;net10.0;net11.0`

## Dependencies

Package references:

- `Microsoft.Extensions.Diagnostics.HealthChecks`

## Package guide

﻿# Jeninnet.CQRS.HealthChecks

`IHealthCheck` reporting CQRS dispatcher availability and circuit-breaker state.

```csharp
services.AddCqrsHealthChecks(); // registers a "cqrs" check
services.AddCqrsSagaHealthChecks(); // registers a "sagas" check when ISagaStore exists
services.AddCqrsRiderHealthChecks(); // registers a "riders" check per named rider
services.AddCqrsRetentionHealthChecks(); // registers a "retention" freshness check
app.MapHealthChecks("/healthz");
```

- `Unhealthy` when no `ICqrsBroker` is registered.
- `Degraded` while any registered circuit breaker is open (names in `Data["openBreakers"]`).
- `sagas` is `Unhealthy` when an active saga has not changed for `SagaHealthOptions.StuckAfter`
  (default 10 minutes); terminal states declared with `Completed()`/`Failure()` are ignored.
- `routing-slips` is `Unhealthy` when a running or compensating slip has not changed for
  `RoutingSlipHealthOptions.StuckAfter` (default 10 minutes); terminal slips are ignored.
- `scheduler` reports due scheduler backlog, degraded/unhealthy at
  `SchedulerHealthOptions.DueDegraded`/`DueUnhealthy` (defaults 100/1000).
- `scheduler-leader` reports the scheduler leadership lease when a leader store is registered.
  Missing leadership is degraded, an unchanged lease older than
  `SchedulerHealthOptions.LeaderStaleAfter` (default 90 seconds) is degraded, and an expired lease
  is unhealthy. Data carries the scope, owner, renewal time, expiry, and age.
- `riders` is `Degraded` before/while riders start or stop, `Unhealthy` when one faulted, and
  `Healthy` when every rider is started; `Data` carries `rider.{name}` for each rider.
- `retention` is `Degraded` before the first successful sweep, after a store failure, or when the
  last success is older than `RetentionHealthOptions.MaxLag` (default two hours).
- `Healthy` otherwise.

## Related packages

- [Jeninnet.CQRS](../packages/jeninnet-cqrs.md)
- [Jeninnet.CQRS.Resilience](../packages/jeninnet-cqrs-resilience.md)
- [Jeninnet.CQRS.Sagas](../packages/jeninnet-cqrs-sagas.md)

## Links

- [Package index](../packages.md)
- [NuGet package](https://www.nuget.org/packages/Jeninnet.CQRS.HealthChecks/)
- [Source](https://github.com/TarekNajem04/Jeninnet.CQRS/tree/main/src/Jeninnet.CQRS.HealthChecks)
- [Package README](https://github.com/TarekNajem04/Jeninnet.CQRS/blob/main/src/Jeninnet.CQRS.HealthChecks/README.md)
- [API reference](xref:Jeninnet.CQRS)
- [Release notes](../releases/v1.0.0-preview.2.md)
