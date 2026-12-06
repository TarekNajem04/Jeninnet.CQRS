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

## Distributed trace context

Every transport envelope carries the W3C `traceparent`, `tracestate`, and `baggage` headers when an
activity is current. Explicit headers and `TransportMessageOptions.TraceContext` win, so an outbox
relay, deferred delivery, dead-letter replay, or scheduler fire keeps the producer trace instead of
adopting the relay's background activity.

The receive pipeline starts a `Transport.Consume` consumer span on `ActivitySource`
`Jeninnet.CQRS` with the envelope's remote parent and restores its baggage. The dispatch span is a
child of that consumer span, so one trace covers producer -> broker -> consumer -> handler. The
consumer span carries `cqrs.message`, `messaging.operation`, `messaging.message.id`,
`messaging.destination.name`, `cqrs.correlation_id`, and `cqrs.tenant` tags.

- `AddCqrsDiagnostics()` is required for consumer spans. Without it, headers are still injected and
  persisted; there is simply no span to sample.
- The HTTP transport keeps the W3C headers unprefixed; other transports store them in their native
  message headers.
- Missing or malformed headers are ignored; the consumer starts a root span instead of failing the
  message.
- Only `Activity.Baggage` is forwarded. The library never adds tenant ids, payloads, or secrets to
  baggage. Keep baggage small (the limit is 8192 characters) and do not use it for secrets.
- The EF Core outbox, deferred, dead-letter, and scheduler rows persist the encoded context in a
  nullable `TraceContext` column; legacy rows without it keep working.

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
