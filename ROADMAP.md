# Roadmap

Direction for Jeninnet.CQRS. Items are ordered by release, not by promised date.
The delivery ledger is maintained in the maintainer's local workspace; this roadmap is the public
summary.

## Release principles

- **Pre-1.0 compatibility.** Until the first official stable `1.0.0.0` release, every release is a
  development and maintenance snapshot. There is no scope freeze; features, fixes, API changes,
  and removals may ship together. Source/binary compatibility between preview packages is not
  guaranteed. Record every intentional change in [MIGRATIONS.md](https://github.com/TarekNajem04/Jeninnet.CQRS/blob/main/MIGRATIONS.md).
- **SemVer after 1.0.0.0.** Previews use `1.0.0-preview.N`, release candidates use `1.0.0-rc.N`,
  stable uses `1.0.0`; after the first stable release, additive features use minor versions and
  breaking changes require a major version.
- **One product version.** `Directory.Build.props` owns the single solution-wide `<Version>`;
  package projects must not declare their own version. `AssemblyVersion`/`FileVersion` stay
  numeric because they cannot carry a prerelease label.
- **Release gates.** The full build, test, format, analyzer, DocFX, AOT, pack, and benchmark
  gates must pass before a preview is tagged.
- **Previews are explicit.** Pin `1.0.0-preview.N`; preview and RC counts are not fixed and can be
  extended when feedback or release-gate evidence requires another pass.

## Status at a glance

| Release line | Status | Scope |
|---|---|---|
| `Unreleased` | **Current development line** | Maintenance plus additive development after `1.0.0-preview.3`; no scope freeze |
| `1.0.0-preview.3` | **Published — 2026-12-13** | MQTTnet 5, Validation preview.5 OpenAPI constraints, outbox conformance, test hardening, sample/docs refresh |
| `1.0.0-preview.2` | **Published — 2026-12-09** | Durability schema versioning, transport hardening, dependency refresh, test-infrastructure work |
| `1.0.0-preview.1` | **Published — 2026-11-22** | First public preview: full feature set, 31 packages |
| `1.0.0-preview.4` … `preview.N` | **Conditional** | Development and maintenance; features and fixes may land together |
| `1.0.0-rc.1` … `rc.N` | **Conditional** | Release-candidate hardening; release-blocking fixes only |
| `1.0.0` | **Planned compatibility boundary** | First official `1.0.0.0`; compiled EF Core models; schema registry |
| `1.1.0-preview.1` … `1.1.0` | **Planned** | Post-1.0 additive capabilities under SemVer |

# Unreleased — next

**Goal:** collect API feedback from `1.0.0-preview.3`, stabilize the public surface for `1.0.0`,
ship compiled EF Core models and schema-registry integration, and revisit the deferred ADRs
(`ADR-0007` GCS claim-check, `ADR-0008` cold-storage export, `ADR-0010` SignalR
`netstandard2.0` client split). Run the quarterly release audit before the next preview.

### Known gaps and dependency pins (2026-12-13)

- OpenAPI per-member constraints are verified on `Jeninnet.Validation.OpenApi` `1.0.0-preview.5`;
  JSON Schema remains the authoritative full contract.
- Validation localization/DataAnnotations bridge completeness is owned by the sibling Validation
  release, not duplicated in CQRS.
- OpenTelemetry messaging semantic conventions and bulk replay/requeue/dead-letter operations are
  post-1.0 tasks.
- Per-transport AOT is certified for InMemory/HTTP/NATS; the other providers are trim-clean, with
  RabbitMQ and MQTT carrying documented reflection exceptions.
- Shared cross-product samples remain a post-1.0 decision.
- Dependency pins: EF Core stays on 10.0.16 for `net10.0` because EF Core 11 ships a `net11.0`
  asset only; the MQTT transport is on MQTTnet 5 for `net10.0;net11.0`, with the 4.3
  `netstandard2.0` package frozen (ADR-0011); the Validation packages stay on
  `1.0.0-preview.5` (published 2026-12-13).
- Exactly-once messaging, event sourcing, multi-region, commercial SLA, and handler authorization
  remain explicit boundaries (ADR-0015–0018).

# 1.0.0-preview.3 — Published, 2026-12-13

**Goal:** ship the release-readiness preview: MQTTnet 5 on modern .NET, Validation preview.5
OpenAPI constraints, a shared outbox conformance contract, zero duplicated lines, and a full
package/docs refresh. See the
[release notes](https://github.com/TarekNajem04/Jeninnet.CQRS/blob/main/docs/releases/v1.0.0-preview.3.md)
for the complete capability summary.

**Remaining after this preview:** collect API feedback; stabilize the public surface for `1.0.0`;
ship compiled EF Core models and schema-registry integration; revisit the deferred ADRs
(`ADR-0007`, `ADR-0008`, `ADR-0010`, `ADR-0011`); run the quarterly release audit.

# 1.0.0-preview.2 — Published, 2026-12-09

**Goal:** continue development and maintenance without a scope freeze. This release closes the
durability and transport review findings: versioned EF schema migrations with a CI schema gate,
HTTP metadata signing, transport poison/lease/cancellation fixes, tenant/type SignalR isolation,
content-addressed claim checks, a dependency refresh, and the completed move of the test suite to
`Jeninnet.Assertions`. Existing preview APIs may change or be removed; see
[MIGRATIONS.md](https://github.com/TarekNajem04/Jeninnet.CQRS/blob/main/MIGRATIONS.md).

**Remaining after this preview:** collect API feedback; stabilize the public surface for `1.0.0`;
ship compiled EF Core models and schema-registry integration; revisit the deferred ADRs
(`ADR-0007` GCS claim-check, `ADR-0008` cold-storage export, `ADR-0010` SignalR
`netstandard2.0` client split, `ADR-0011` MQTTnet 5); run the quarterly release audit.

# 1.0.0-preview.1 — Published, 2026-11-22

**Goal:** the first public preview of the complete feature set. It ships in-process dispatch and
durability, validation/result adapters, sagas and scheduling,
RabbitMQ/Kafka/Azure Service Bus/AWS/MQTT/HTTP/SignalR transports, contracts, observability,
docs, AOT, and 31 packages. Release gates: 0/0 Debug/Release builds, 28/28 test-assembly runs,
DocFX 0/0, AOT smoke, 31 packages/29 symbols, and the dispatch benchmark fast set.

**Remaining after this preview:** collect API feedback; stabilize the public surface for `1.0.0`;
ship compiled EF Core models and schema-registry integration; revisit the deferred ADRs
(`ADR-0007` GCS claim-check, `ADR-0008` cold-storage export, `ADR-0010` SignalR
`netstandard2.0` client split, `ADR-0011` MQTTnet 5); run the quarterly release audit.

## Completed

- [x] Core abstractions: commands, queries, handlers, dispatcher, broker, pipeline behaviors
- [x] Source-generated handler registration (`Jeninnet.CQRS.Generators`)
- [x] Pipeline behaviors: caching, idempotency, resilience (retry/circuit-breaker), logging, error handling
- [x] Validation behavior backed by the standalone `Jeninnet.Validation` engine (NuGet)
- [x] FluentValidation bridge
- [x] `.NET 10` + `.NET 11` / C# 15 baseline
- [x] Test suite on `Jeninnet.Assertions` with the MSTest adapter
- [x] Shared platform repository layout (`.github`, `scripts`, `.config`, solution folders)
- [x] Notification fan-out, streaming queries, transaction behavior, diagnostics, health checks, rate limiting, handler test-kit, misuse analyzers
- [x] In-process scheduled delivery, one-generic void-handler dispatch, durable EF Core idempotency store
- [x] Result-type pipeline (`ErrorOr`, `FluentResults` adapters, opt-in)
- [x] NativeAOT trim smoke for the generated path with a CI publish job
- [x] Samples (Console, WebApi, EndToEnd, AotSmoke) with run instructions; root getting-started README
- [x] Durable deferred delivery with startup recovery and a relay seam

## Wave 1 — in-process foundation

- [x] Convention-based handler discovery (`CQRS-21`)
- [x] Cascading messages (`CQRS-22`)
- [x] Typed exception handlers and actions (`CQRS-23`)
- [x] Startup DI validation (`CQRS-24`)
- [x] Keyed concurrency partitioning (`CQRS-25`)
- [x] `CSharpFunctionalExtensions` result adapter (`CQRS-30`)
- [x] Batch dispatch and message versioning (`CQRS-36`)
- [x] Graceful shutdown draining (`CQRS-37`)

## Wave 2 — durable core and tooling

- [x] Dead-letter store and replay (`CQRS-26`)
- [x] Durable notification outbox (`CQRS-27`)
- [x] Pluggable serializer and claim-check (`CQRS-28`)
- [x] Distributed cache behavior (`CQRS-29`)
- [x] Durability observability (`CQRS-31`)
- [x] Benchmarks, API docs site, publish + coverage gates (`CQRS-33`, `CQRS-34`, `CQRS-35`)

## Wave 3 — transports

- [x] Transport abstractions + in-memory transport (`CQRS-41`)
- [x] RabbitMQ (`CQRS-42`), Kafka (`CQRS-43`), Azure Service Bus (`CQRS-44`), AWS SQS/SNS (`CQRS-45`)
- [x] Serialization formats (`CQRS-46`), outbox relay workers (`CQRS-47`)
- [x] Request/response over a transport (`CQRS-50`)

## Wave 4 — sagas and scheduling

- [x] Saga state machine + EF persistence (`CQRS-48`)
- [x] Saga timeouts, compensation, observability (`CQRS-49`)
- [x] Persistent message scheduler (`CQRS-51`)

## Wave 5 — reach and quality

- [x] Multi-tenancy (`CQRS-52`)
- [x] `netstandard2.0` for every package that can (`CQRS-53`)
- [x] `net462` for the dispatch packages (`CQRS-54`)
- [x] Mutation testing gate (`CQRS-55`)

## Wave 6 — messaging completeness

- [x] Consumer endpoints, filters, middleware, and inbox (`CQRS-56`, `CQRS-57`)
- [x] Routing slips, distributed jobs, observers, saga harness, claim-check providers (`CQRS-58`–`CQRS-62`)
- [x] Multi-transport riders and retention archives (`CQRS-63`, `CQRS-64`)
- [x] Zero-dependency message contracts (`CQRS-65`)
- [x] HTTP, SignalR, and MQTT transports (`CQRS-66`, `CQRS-67`)
- [x] Release audit, ADR registry, and quarterly process (`CQRS-68`)

## Post-preview / 1.0.0 candidates

- [ ] Stabilize the public surface toward `1.0.0`
- [ ] Compiled EF Core models for the durable stores (trimming)
- [ ] Schema registry integration for contract-first messaging
- [ ] Post-1.0 sample decision: [ADR-0012](https://github.com/TarekNajem04/Jeninnet.CQRS/blob/main/docs/adr/ADR-0012-shared-jeninnet-samples.md) keeps focused samples in their owning repositories and creates `Jeninnet.Samples` only after two cross-product showcases ship.
- [x] Enterprise transport boundary: [ADR-0013](https://github.com/TarekNajem04/Jeninnet.CQRS/blob/main/docs/adr/ADR-0013-enterprise-transport-boundary.md) keeps ActiveMQ/Artemis, Pulsar, IBM MQ, Solace, and MSMQ as provider integration boundaries.
- [x] Dapr boundary: [ADR-0014](https://github.com/TarekNajem04/Jeninnet.CQRS/blob/main/docs/adr/ADR-0014-dapr-sidecar-boundary.md) keeps Dapr pub/sub as a sidecar and application integration boundary; no first-party Dapr transport or workflow bridge is added in the 1.x line.
- [x] Host boundaries: [ADR-0015](https://github.com/TarekNajem04/Jeninnet.CQRS/blob/main/docs/adr/ADR-0015-host-boundaries.md) keeps handler authorization host-owned, TTL/priority provider-specific, and multi-region deployment-owned in the 1.x line.
- [x] Support boundary: [ADR-0016](https://github.com/TarekNajem04/Jeninnet.CQRS/blob/main/docs/adr/ADR-0016-community-support-boundary.md) keeps support community-only through GitHub issues and feature requests under MIT; no paid SLA is offered.
- [x] Exactly-once boundary: [ADR-0017](https://github.com/TarekNajem04/Jeninnet.CQRS/blob/main/docs/adr/ADR-0017-at-least-once-delivery.md) keeps at-least-once delivery with inbox/idempotency and rejects an end-to-end exactly-once promise.
- [x] Event-sourcing boundary: [ADR-0018](https://github.com/TarekNajem04/Jeninnet.CQRS/blob/main/docs/adr/ADR-0018-event-sourcing-boundary.md) keeps event stores and projections as an application integration boundary; no first-party event store is added in the 1.x line.
