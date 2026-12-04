# Diagnostics and Health Checks

## Problem

You need to see what the CQRS runtime is doing and detect unhealthy broker/store/backlog conditions.

## Packages

- `Jeninnet.CQRS.Diagnostics`
- `Jeninnet.CQRS.HealthChecks`

## Typical setup

```powershell
dotnet add package Jeninnet.CQRS.Diagnostics --version 1.0.0-preview.2
dotnet add package Jeninnet.CQRS.HealthChecks --version 1.0.0-preview.2
```

Register diagnostics/health checks in the host and expose health endpoints through your application host.

## Verification

- Dispatch a message and confirm traces/metrics are emitted.
- Simulate a broken dependency and confirm the relevant health check reports unhealthy/degraded.

## Limits and notes

- Telemetry is only useful when correlated with message IDs/tenant IDs safely.
- Avoid logging sensitive payload data.
- Health checks should represent actionable readiness/liveness signals.

## Links

- [Diagnostics](../packages/jeninnet-cqrs-diagnostics.md)
- [Health checks](../packages/jeninnet-cqrs-healthchecks.md)
