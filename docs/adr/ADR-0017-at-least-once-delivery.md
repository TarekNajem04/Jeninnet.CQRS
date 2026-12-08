# ADR-0017 — Delivery is at-least-once; end-to-end exactly-once is not promised

**Status:** Accepted · **Date:** 2026-12-08 · **Review:** 2027-06-30

## Context

Jeninnet.CQRS moves messages through in-process dispatch, brokers, an outbox relay, deferred
delivery, dead letters, and durable inbox/idempotency stores. Those components cross process,
database, and broker boundaries. No permissive peer in the 2026-12-06 comparison proves end-to-end
exactly-once delivery across all of them.

"Exactly-once" means different things at each layer:

- a broker can deduplicate a producer retry or commit an offset atomically inside its own scope;
- a consumer can deduplicate a message id inside a lease window;
- an application can make a side effect idempotent with a unique key;
- a database and a broker cannot be committed atomically without a distributed transaction or a
  provider-specific protocol.

A crash after a business commit but before the outbox stage can lose a message. A crash after a side
effect but before inbox completion can replay it. A lease can expire while the original owner is
still working. A broker transaction does not make an external HTTP call, email, or warehouse update
idempotent. Calling any one of these "exactly-once" would hide the remaining failure windows.

## Options

| Option | Benefits | Costs / risks |
|---|---|---|
| 1. Promise end-to-end exactly-once | Strongest marketing claim | Requires atomic commit across broker, application store, and side effects; distributed transactions or provider-specific fencing; impossible to make portable; false for most real integrations |
| 2. At-least-once with idempotent handlers, inbox, and outbox | Honest and portable; duplicates become harmless; each transport keeps its native acknowledgement semantics | Handlers and side effects must be idempotent; deduplication windows are bounded; operators must monitor dead letters and lease expiry |
| 3. At-most-once | No duplicate delivery | Drops messages on failure; unacceptable for commands, events, and durable work |
| 4. Broker-specific exactly-once only | Uses native Kafka or similar transactions | Not portable; still does not cover application side effects or other stores; creates a misleading product-wide claim |

## Decision

Adopt **option 2**. **At-least-once is the public delivery guarantee.** End-to-end exactly-once is
not promised by Jeninnet.CQRS, any transport package, the outbox, the inbox, idempotency stores, or
the documentation.

The supported pattern is:

- stage outgoing commands/notifications in the transactional outbox where the business transaction
  can include the stage;
- use the consumer inbox or idempotency behavior for duplicate suppression;
- make handler side effects idempotent with a stable business key;
- expect duplicates after a lease expiry, restart, replay, or broker redelivery;
- move exhausted messages to dead letters and replay only idempotent handlers;
- use provider-specific transactions only inside that provider's documented scope, never as a
  cross-system exactly-once promise.

Broker transactions, Kafka transactions/Streams EOS, idempotent producers, and provider deduplication
remain provider capabilities. They do not become a portable Jeninnet guarantee. The public wording
for `CQRS-124` and every transport package uses **at-least-once**.

## Consequences

- No runtime, package, API, or transport behavior change.
- Documentation and release notes must not claim exactly-once delivery, exactly-once handler
  execution, or exactly-once side effects.
- The outbox remains at-least-once: a crash between the business commit and the durable stage can
  still lose that message.
- The inbox/idempotency store reduces duplicates inside its lease and retention window; it is not an
  infinite deduplication log.
- Replay, dead-letter recovery, sagas, and scheduling inherit the same at-least-once rule. A saga
  transition and its follow-up effects are one durable write (`SagaEffects`); recovery replays a
  committed effect until it completes, but a crash after execution and before completion may replay
  it again.
- Teams that require stronger guarantees must add provider-specific transactions, an idempotent
  external system, or a dedicated exactly-once protocol outside this library.

## Revisit trigger

Review by **2027-06-30**, or earlier when any of these occurs:

- a portable protocol proves end-to-end exactly-once across a broker, an application store, and
  external side effects, including crash and unknown-commit outcomes;
- a supported transport can expose an exactly-once contract without narrowing the package to one
  broker and without hiding application-side failure windows;
- two production adopters require and fund a conformance suite for a provider-specific exactly-once
  mode;
- a peer changes its public guarantee and the comparison needs a new boundary decision.

A broker-only feature is not enough to reopen this ADR. The decision is about the end-to-end
guarantee, not about one hop.

## References

- `CQRS-118` exactly-once boundary decision
- `CQRS-124` transactional command outbox, which must use at-least-once wording
- [Outbox and inbox guide](../guides/outbox-inbox.md)
- [Idempotency guide](../guides/idempotency.md)
- [Transport guide](../guides/transports.md)
- [Operations guide](../guides/operations.md)
