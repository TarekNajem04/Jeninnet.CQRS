# ADR-0015 — Handler authorization, TTL/priority, and multi-region stay host boundaries

**Status:** Accepted · **Date:** 2026-12-07 · **Review:** 2027-06-30

## Context

Three capabilities depend on the host, the broker, or the deployment topology rather than on the
in-process dispatcher:

- **Handler-level authorization.** The ASP.NET Core endpoint package already carries authorization
  metadata (`RequireAuthorization`, policy/role names) on generated endpoints. Enforcing the same
  policy inside the dispatcher would require an identity/authorization dependency in the core, a
  policy evaluation model for every transport, and a trusted caller identity on messages.
- **Per-message TTL and priority.** Brokers express these differently: some have native
  expiration/priority, some map them to queues or headers, and some have neither. A portable
  envelope field would be silently ignored by providers that cannot enforce it, which is worse than
  an explicit provider boundary.
- **Multi-region and geo-replication.** Outbox, inbox, idempotency, and saga stores provide local
  durability. Cross-region replication, conflict ownership, failover, and active-active routing are
  deployment architecture decisions. A library cannot promise global ordering or exactly-once
  delivery across regions.

The peer audit records these as adjacent gaps rather than missing mediator features. The project
needs one decision record so users know which capabilities are host-owned, which remain
provider-specific, and what evidence would justify a first-party abstraction.

## Options

| Area | Option | Benefits | Costs / risks |
|---|---|---|---|
| Handler authorization | Enforce authorization in the dispatcher | One place for every transport | Adds identity/authorization dependencies to core; messages need a trusted principal; provider-neutral policy evaluation is hard; host middleware is bypassed |
| Handler authorization | Keep endpoint metadata and host enforcement | Uses ASP.NET Core policies, filters, and middleware; no core identity dependency | In-process callers and non-HTTP transports must enforce their own policy or pipeline behavior |
| TTL / priority | Add portable envelope fields now | One API for every transport | Providers without native support ignore or approximate them; semantics, clock skew, and dead-letter interaction are undefined |
| TTL / priority | Keep provider-specific options | Honest behavior and native features | No portable API; users must learn each provider |
| Multi-region | Build replication/routing into the library | One deployment story | Huge scope; cannot guarantee global ordering or exactly-once; conflicts with each provider's replication model |
| Multi-region | Keep it a deployment boundary | Honest durability scope; users choose the topology | No first-party geo-replication recipe beyond documentation |

## Decision

Keep all three as **host, broker, or deployment boundaries** in the 1.x line.

### Handler-level authorization

- The core dispatcher does **not** enforce authorization. It remains usable in-process, in tests,
  and in non-HTTP hosts without an identity stack.
- `Jeninnet.CQRS.AspNetCore` keeps carrying endpoint authorization metadata. Hosts apply
  `RequireAuthorization`, policies, roles, endpoint filters, or a small application pipeline
  behavior before the handler runs.
- A transport consumer that needs authorization must establish the caller identity in its own
  receive pipeline. The library does not infer a principal from message headers.
- No new authorization package, dependency, or public contract is added by this decision.

### TTL and priority

- TTL and priority remain **provider-specific transport options**. The supported transports expose
  native behavior where the provider has it; the core envelope does not gain portable TTL/priority
  fields.
- Documentation must state the provider behavior and its limits. A provider that cannot enforce a
  requested semantic must fail or document the approximation; it must not silently claim support.
- A portable contract is reconsidered only when at least two transports can implement identical
  semantics, including clock source, dead-letter interaction, and ordering guarantees.

### Multi-region and geo-replication

- Outbox, inbox, idempotency, and saga stores are **local durability** mechanisms. They do not
  provide global ordering, cross-region exactly-once delivery, or automatic conflict resolution.
- Multi-region deployment, replication, failover, and active-active routing stay with the
  application and platform. The library documents the constraints and the idempotency/ownership
  patterns; it does not add a replication engine.
- Handlers that can run in more than one region must be idempotent and must define aggregate
  ownership or conflict resolution outside the dispatcher.

## Consequences

- No package, dependency, public API, or runtime behavior change.
- The peer matrix records handler-level authorization as a deliberate boundary (`—`) and keeps
  TTL/priority as partial (`◐`) because provider support is uneven. Multi-region remains a
  boundary.
- The endpoint package keeps its authorization metadata; handler code must not assume the
  dispatcher enforces it.
- Existing transports keep their provider-specific TTL/priority behavior and documentation.
- The ASP.NET Core authorization stack and provider SDKs remain outside the NativeAOT claim.
- No commercial support or cross-region SLA is implied.

## Revisit trigger

Review by **2027-06-30**, or earlier when any of these occurs:

- two production adopters need the same handler-authorization contract across at least two
  transports and provide a trusted-principal design;
- two transports prove identical TTL/priority semantics with a conformance test and a shared
  failure model;
- the project ships a supported multi-region deployment recipe with conflict ownership and
  failover evidence;
- a peer makes one of these capabilities a first-party contract and changes the adoption
  calculus;
- a security or compliance requirement makes host-only authorization insufficient.

Each area reopens independently. A decision for TTL/priority does not approve a dispatcher
authorization model, and a multi-region recipe does not imply global exactly-once delivery.

## References

- `CQRS-141` host boundary decision
- [ADR-0013](ADR-0013-enterprise-transport-boundary.md) enterprise transport boundary
- [ADR-0014](ADR-0014-dapr-sidecar-boundary.md) Dapr sidecar boundary
- [Transport guide](../guides/transports.md)
- [ASP.NET Core package](../packages/jeninnet-cqrs-aspnetcore.md)
- `CQRS-118` exactly-once boundary and `CQRS-120` event-sourcing boundary
