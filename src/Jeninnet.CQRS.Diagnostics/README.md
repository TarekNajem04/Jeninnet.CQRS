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