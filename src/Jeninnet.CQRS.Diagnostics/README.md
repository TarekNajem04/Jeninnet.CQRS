# Jeninnet.CQRS.Diagnostics

OpenTelemetry tracing and metrics for the Jeninnet CQRS pipeline.

## Usage

```csharp
services.AddCqrsDiagnostics(); // or AddCqrsDiagnostics(o => o.EnableTracing = false)
```

The `DiagnosticsBehavior<TRequest, TResponse>` runs outermost (`PipelineOrder.DIAGNOSTICS`)
and produces, per dispatch:

- a `Dispatch` span on `ActivitySource` `Jeninnet.CQRS` with `cqrs.request` and
  `cqrs.response` tags and an Ok/Error status (exceptions are recorded on the span);
- a `dispatch.duration` histogram (ms) tagged with request type and outcome
  (`success`, `failure`, `cancelled`) on meter `Jeninnet.CQRS`;
- a `dispatch.errors` counter increment tagged with request and exception types.

Wire any OpenTelemetry SDK exporter (OTLP, console, Prometheus) to consume them.
With both options disabled the behavior is a single-await pass-through.

## Schema catalogue

The `Jeninnet.CQRS.Diagnostics.Schema` namespace provides build-time tooling over message types:

```csharp
var manifest = MessageSchemaGenerator.Generate(typeof(OrderPlaced).Assembly);
var json = MessageSchemaJson.Write(manifest);
var jsonSchema = MessageSchemaJsonSchema.Write(manifest);
var openApi = MessageSchemaOpenApi.Write(manifest);
var asyncApi = MessageSchemaAsyncApi.Write(manifest);
var report = MessageSchemaCompatibility.Check(baseline, manifest);
```

`MessageSchemaGenerator` is reflection-based and intended for the CLI/build pipeline, not the
runtime dispatch path. The manifest is deterministic; `MessageSchemaCompatibility` enforces the
same-version rules. The [schema registry guide](https://github.com/TarekNajem04/Jeninnet.CQRS/blob/main/docs/guides/schema-registry.md)
documents the ownership and review policy.

## Observability recipes

`CqrsObservability` lists the documented metrics, span tags, and the metric-label allow-list. The
repository ships an import-ready Grafana dashboard and Prometheus alerts under `observability/`.
Never use message id, correlation id, tenant, handler, or saga id as a metric label.

## Graph diagnostics

```csharp
services.AddCqrsRoutingDiagnostics(); // after handlers and transports
```

Resolve `ICqrsRegistrationDiagnostics` to list handlers and explain a candidate type, or
`ICqrsRoutingDiagnostics` to preview subscriptions, explain a route, and describe the topology.
Results are stable DTOs with `ToText()` and JSON serialization; they never include payloads or
connection strings. The diagnostics read the service-collection snapshot and do not start a
transport or connect to a broker.

## Distributed trace context

`AddCqrsDiagnostics()` also registers the transport tracing seam. Producer headers are written by
the core envelope factory from the current activity, and the receive pipeline starts a
`Transport.Consume` consumer span with the envelope's remote parent and baggage. The dispatch span
then becomes its child. Outbox, deferred, dead-letter, and scheduler rows persist the encoded
context in the EF `TraceContext` column, so a restart or relay pass keeps the original trace.

Without `AddCqrsDiagnostics()`, headers and durable context are still produced but no consumer span
is started. Malformed or missing W3C headers are tolerated, baggage is capped at 8192 characters,
and only `Activity.Baggage` is forwarded. Never use baggage for secrets or payload data.

## AsyncAPI export

```csharp
var asyncApi = MessageSchemaAsyncApi.Write(manifest, new AsyncApiExportOptions {
    Title = "Orders",
    Version = "2.0.0",
    Routes = new Dictionary<string, AsyncApiMessageRoute> {
        [typeof(OrderPlaced).FullName!] = new("orders.order-placed", AsyncApiMessageRole.Send),
    },
});
```

`MessageSchemaAsyncApi` emits an AsyncAPI 3.1 document from the same manifest definitions used by
JSON Schema and OpenAPI. Commands/queries are `receive` operations on queue addresses; events are
`send` operations on topic addresses. The CLI supplies routes from `TransportNamingConvention`, and
callers can override any message with `AsyncApiExportOptions.Routes`. The writer is deterministic,
does not emit servers or credentials, and includes a shared `CqrsTransportHeaders` schema with
correlation, tenant, and W3C trace headers.
