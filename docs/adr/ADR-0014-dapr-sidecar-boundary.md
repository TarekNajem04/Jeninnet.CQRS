# ADR-0014 — Dapr pub/sub stays a sidecar and application integration boundary

**Status:** Accepted · **Date:** 2026-12-07 · **Review:** 2027-06-30

## Context

Dapr is a sidecar runtime, not a .NET messaging library. Its pub/sub building block exposes an
HTTP/gRPC API, wraps a broker component (Redis, RabbitMQ, Kafka, Azure Service Bus, and others),
adds CloudEvents envelopes, subscriptions, retries, and dead-letter policy, and owns the sidecar
lifecycle. The application still owns the broker component, credentials, subscription resources,
mTLS/API tokens, resiliency configuration, and the deployment topology.

Jeninnet.CQRS already exposes `IMessageTransport`, `IMessageTransportHandler`, the receive pipeline,
the outbox relay, and transport riders. A Dapr adapter would sit above that abstraction and translate
CQRS envelopes into Dapr's HTTP/gRPC contract while Dapr translates them again for the broker. That
is a second abstraction layer, not a missing provider.

The 2026-12-06 peer audit left Dapr pub/sub as an unowned transport row and the sidecar boundary as
an adjacent-platform row. The project needs one recorded decision so users know whether to expect a
first-party package, a state/workflow bridge, or an application-owned integration.

## Options

| Option | Benefits | Costs / risks |
|---|---|---|
| 1. Ship a first-party Dapr pub/sub transport package | One installation path; CQRS users can target Dapr without writing an adapter | Duplicates Dapr's own abstraction; sidecar lifecycle and component YAML remain application-owned; needs sidecar + broker test infrastructure; retry/dead-letter semantics are split across two layers; AOT/trimming is unproven |
| 2. Ship a Dapr state/workflow bridge package | Connects CQRS orchestration to Dapr workflows and state stores | Expands the product into actors, workflows, state, secrets, and service invocation; each building block needs its own contract and support statement; no demand evidence |
| 3. Keep Dapr as a documented integration boundary | Preserves the transport abstraction and package set; the application owns the sidecar and component lifecycle; users can integrate without forking | No first-party installation or support story; the application writes and tests the adapter; Dapr users must map CloudEvents and subscription semantics themselves |

## Decision

Adopt **option 3**. Jeninnet.CQRS will not add a first-party Dapr pub/sub transport, state-store
bridge, workflow bridge, actors runtime, secrets client, or service-invocation package in the 1.x
line.

Dapr is treated as a **sidecar and application integration boundary**:

- The application owns the Dapr sidecar, component YAML, broker credentials, subscriptions,
  resiliency policies, API tokens/mTLS, dead-letter configuration, and deployment.
- The supported seam remains `IMessageTransport`, `IMessageTransportHandler`, the receive pipeline,
  and the outbox relay. An application or community adapter may implement those contracts against
  the Dapr pub/sub API; it owns the Dapr SDK/HTTP dependency, CloudEvents mapping, retry mapping,
  tests, and support.
- Applications may also call the Dapr pub/sub API directly and dispatch received messages through
  the CQRS dispatcher. This is an application integration, not a Jeninnet package.
- The outbox relay may publish through a Dapr-backed adapter, but that remains at-least-once. This
  ADR makes no exactly-once claim and does not move the outbox table into Dapr state.
- Dapr state, workflows, actors, secrets, and service invocation are separate building blocks. A
  future integration requires its own decision record and demand evidence; this ADR does not
  approve them by implication.

## Consequences

- The package count is unchanged; no runtime, transport, or dependency behavior changes.
- The transport matrix records Dapr pub/sub as a deliberate boundary (`—`) rather than a missing
  first-party transport. The adjacent Dapr sidecar row remains a boundary as well.
- The transport guide links this ADR so users can choose between a direct Dapr integration and a
  CQRS transport adapter without assuming a supported package exists.
- The ASP.NET Core subscription endpoint, Dapr SDK, and sidecar remain outside the NativeAOT claim.
- No commercial partnership, support SLA, or vendor endorsement is created.
- A future first-party Dapr package requires a new ADR and task with named adopters, a maintained
  client contract, a shared-contract conformance suite, a security-response owner, and an AOT
  statement.
- Verification is documentation-only: the ADR registry, table of contents, transport guide,
  roadmap, and parity ledger must agree. No code or package test is added by this decision.

## Revisit trigger

Review by **2027-06-30**, or earlier when any of these occurs:

- two production adopter requests arrive with a named owner and a willingness to run the shared
  transport contract against a Dapr sidecar and supported broker components;
- Dapr ships a supported sidecarless or embedded .NET hosting mode that removes the deployment
  coupling;
- Dapr pub/sub publishes a stable .NET transport contract with an AOT/trimming statement and
  portable conformance tests;
- a peer ships a first-party Dapr package and changes the adoption calculus;
- a security advisory, licence change, or vendor support change alters the integration cost.

State, workflow, actors, and service invocation are not reopened by this review. They require a
separate decision with their own adoption evidence.

## References

- `CQRS-138` Dapr integration boundary decision
- [ADR-0013](ADR-0013-enterprise-transport-boundary.md) enterprise transport boundary
- [Transport guide](../guides/transports.md)
- [Dapr pub/sub building block](https://docs.dapr.io/developing-applications/building-blocks/pubsub/)
- [Dapr sidecar and component configuration](https://docs.dapr.io/operations/components/)
- `CQRS-118` exactly-once boundary and `CQRS-120` event-sourcing boundary for the related limits
