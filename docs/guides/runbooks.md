# Runbooks

## Outbox backlog is growing

```promql
sum(cqrs_outbox_pending)
```

1. Check the outbox relay logs and the last publish error.
2. Check the transport health and reconnect state.
3. Inspect the oldest row with the outbox admin store.
4. Do not purge leased rows; stop the relay first if a destructive purge is required.

Alert: `CqrsOutboxBacklog` in `observability/prometheus/cqrs-alerts.yml`.

## Dead letters are growing

```promql
sum(cqrs_deadletter_count)
```

1. List dead letters by type and tenant.
2. Inspect the payload and last error.
3. Fix the handler or dependency.
4. Replay only when the handler is idempotent; verify one execution.
5. Confirm the dead-letter count falls.

Alert: `CqrsDeadLetterGrowth`.

## Handlers are slow

```promql
histogram_quantile(0.95, sum(rate(dispatch_duration_bucket[5m])) by (le, cqrs_request))
```

1. Identify the slow `cqrs_request`.
2. Check downstream stores/transport latency.
3. Check retry and circuit-breaker state.
4. Add a timeout or reduce the work; do not hide the latency with a larger timeout alone.

Alert: `CqrsSlowHandlers`.

## Deferred work is late

```promql
max(cqrs_deferred_oldest_due_seconds)
```

1. Check the deferred pump health and last error.
2. Check the scheduler clock and due backlog.
3. Inspect the oldest deferred row; replay or reschedule deliberately.

## Scheduled lag

```promql
max(cqrs.deferred.oldest_due_seconds)
```

Use the scheduler/admin view to find the due row. Do not advance production clocks to skip work.

## Dashboard

Import `observability/grafana/cqrs-dashboard.json`, select the Prometheus data source, and keep the
`DS_PROMETHEUS` variable. The dashboard uses only the metrics documented in
[CqrsObservability](../guides/observe-application.md).

## Health checks

- `cqrs` — broker missing or circuit breaker open.
- `cqrs-configuration` — configuration report has errors.
- `deferred`/`outbox` — backlog thresholds.
- `sagas`/`routing-slips` — stuck active rows.
- `scheduler` — due backlog.
- `retention` — last successful sweep too old.

Each result includes a human-readable description and structured `Data` where applicable.
