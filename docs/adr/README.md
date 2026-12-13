# Architecture Decision Records

Every capability we do not ship, every framework/TFM boundary, and every dependency choice
that limits reach is recorded here. An ADR is a decision record, not a TODO: it must state the
context, the decision, the consequences, and the concrete event plus date that would reopen it.

Use [TEMPLATE.md](TEMPLATE.md) for new records. Number them sequentially, keep the status and
dates current, and add the row to this registry in the same commit.

## Registry

| ADR | Decision | Status | Date | Revisit |
|---|---|---|---|---|
| [ADR-0001](ADR-0001-validation-netstandard2.md) | Validation package stays off `netstandard2.0` | Accepted (blocked) | 2026-11-18 | 2026-12-31 |
| [ADR-0002](ADR-0002-results-netstandard2.md) | Result adapters stay off `netstandard2.0` | Accepted (blocked transitively) | 2026-11-18 | 2026-12-31 |
| [ADR-0003](ADR-0003-fluentvalidation-netstandard2.md) | FluentValidation bridge stays off `netstandard2.0` | Accepted (vendor-blocked) | 2026-11-18 | 2026-12-31 |
| [ADR-0004](ADR-0004-efcore-netstandard2.md) | EF Core stores stay on modern TFMs (`net10.0;net11.0`) | Accepted (vendor-blocked) | 2026-11-18 | 2026-12-31 |
| [ADR-0005](ADR-0005-aspnetcore-netstandard2.md) | ASP.NET Core endpoint mapping stays on modern TFMs | Accepted (framework-blocked) | 2026-11-18 | Framework boundary |
| [ADR-0006](ADR-0006-net462-dispatch-boundary.md) | `net462` reach is limited to dispatch/observability | Accepted | 2026-11-18 | 2026-12-31 |
| [ADR-0007](ADR-0007-gcs-claim-check-deferred.md) | Google Cloud Storage claim-check provider is deferred | Accepted | 2026-11-19 | 2027-03-31 |
| [ADR-0008](ADR-0008-cold-storage-export-deferred.md) | Cold-storage export is deferred | Accepted | 2026-11-19 | 2027-03-31 |
| [ADR-0009](ADR-0009-handler-contracts-stay-in-core.md) | Handler and dispatcher interfaces stay in core | Accepted | 2026-11-19 | 2027-03-31 |
| [ADR-0010](ADR-0010-signalr-modern-tfms.md) | SignalR transport stays on modern TFMs | Accepted | 2026-11-19 | 2027-03-31 |
| [ADR-0011](ADR-0011-mqttnet-5-modern-tfm.md) | MQTT 5 is the primary transport; MQTTnet 4 stays frozen | Accepted | 2026-12-11 | 2027-06-30 |
| [ADR-0012](ADR-0012-shared-jeninnet-samples.md) | Cross-product samples use a hybrid model; shared repo only after two showcases | Accepted (post-1.0) | 2026-12-05 | 2027-03-31 / two showcases |
| [ADR-0013](ADR-0013-enterprise-transport-boundary.md) | ActiveMQ/Artemis, Pulsar, IBM MQ, Solace, and MSMQ stay provider integration boundaries | Accepted | 2026-12-07 | 2027-06-30 |
| [ADR-0014](ADR-0014-dapr-sidecar-boundary.md) | Dapr pub/sub stays a sidecar and application integration boundary | Accepted | 2026-12-07 | 2027-06-30 |
| [ADR-0015](ADR-0015-host-boundaries.md) | Handler authorization, TTL/priority, and multi-region stay host boundaries | Accepted | 2026-12-07 | 2027-06-30 |
| [ADR-0016](ADR-0016-community-support-boundary.md) | Support stays community-only through GitHub under MIT | Accepted | 2026-12-08 | 2027-06-30 |
| [ADR-0017](ADR-0017-at-least-once-delivery.md) | Delivery is at-least-once; end-to-end exactly-once is not promised | Accepted | 2026-12-08 | 2027-06-30 |
| [ADR-0018](ADR-0018-event-sourcing-boundary.md) | Event sourcing stays an integration boundary; no first-party event store | Accepted | 2026-12-08 | 2027-06-30 |

## Quarterly review

The internal parity audit checklist is the re-audit source. During each review, check the registry for records
whose revisit date has passed, re-evaluate the dependency/TFM evidence, and mark superseded
records instead of deleting them.
