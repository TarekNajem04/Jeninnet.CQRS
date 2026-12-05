# Observe a CQRS application

## Enable

```csharp
builder.Services.AddCqrsDiagnostics();
builder.Services.AddCqrsHealthChecks();
builder.Services.AddCqrsDurabilityHealthChecks();
```

The diagnostics behavior runs outermost, so the span and histogram cover the whole pipeline.

## Spans

Each dispatch starts an internal `Dispatch` span on `ActivitySource` `Jeninnet.CQRS`.

| Tag | Meaning |
|---|---|
| `cqrs.request` | request type full name |
| `cqrs.response` | response type full name |
| `cqrs.outcome` | `success`, `failure`, or `cancelled` |
| `cqrs.exception` | exception type on failures |
| `cqrs.correlation_id` | activity id; use this to join logs and downstream spans |
| `cqrs.handler` | handler tag when supplied by an integration |
| `cqrs.transport` | transport tag when supplied by an integration |
| `cqrs.tenant` | tenant tag when supplied by an integration |
| `cqrs.saga_id` | saga correlation id when supplied by an integration |
| `cqrs.retry_count` | retry attempt when supplied by an integration |

Parent/child links follow the normal `Activity` rules. If an HTTP server span exists, dispatch spans
become its children.

## Metrics

| Metric | Type | Unit | Allowed labels |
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

`CqrsObservability` exposes the same catalogue and the label allow-list in code. Never add message
id, correlation id, tenant, handler, or saga id as a metric label; they are high-cardinality span
tags only.

## Correlating one request end to end

1. Start at the HTTP server span for the request.
2. Find the child `Dispatch` span; copy its `cqrs.correlation_id`.
3. Search logs for that id and for the same trace id.
4. Follow outgoing `Send`/`Publish` spans to the transport.
5. For a saga, use `cqrs.saga_id` on the saga span.
6. For a failure, follow the dead-letter entry and replay only after confirming idempotency.

## Health checks

`CqrsHealthCheck` reports broker availability and open circuit breakers.
`CqrsConfigurationHealthCheck` aggregates the configuration report.
Durability checks report backlog with a reason in the `Description`; use their `Data` values for
dashboards rather than parsing the text.

## Assets

- `observability/grafana/cqrs-dashboard.json`
- `observability/prometheus/cqrs-alerts.yml`

## Limits

No payload or secret is recorded in a span or metric. Message ids and correlation ids never become
metric labels. Renaming a metric is a breaking change; keep the documented names stable.
