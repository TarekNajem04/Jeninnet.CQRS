# CQRS observability assets

- `grafana/cqrs-dashboard.json` — import into Grafana and select the Prometheus data source.
- `prometheus/cqrs-alerts.yml` — starting alerts for outbox backlog, dead-letter growth, and slow
  handlers.

The panels use only the metrics documented in `CqrsObservability.Metrics`:

| Metric | Type | Unit | Labels |
|---|---|---|---|
| `dispatch.duration` | histogram | ms | request type, outcome |
| `dispatch.errors` | counter | 1 | request type, outcome, exception type |
| `cqrs.deferred.pending` | gauge | rows | store |
| `cqrs.deferred.oldest_due_seconds` | gauge | s | store |
| `cqrs.outbox.pending` | gauge | rows | store |
| `cqrs.outbox.published` | counter | 1 | transport |
| `cqrs.outbox.failed` | counter | 1 | transport |
| `cqrs.outbox.lag_seconds` | gauge | s | transport |
| `cqrs.deadletter.count` | gauge | rows | store |

Prometheus normalizes dotted names to underscores (`dispatch_duration_count`,
`dispatch_duration_bucket`, `cqrs_outbox_pending`, ...). Do not add message id, correlation id,
tenant, handler, or saga id as metric labels; they are span tags only.
