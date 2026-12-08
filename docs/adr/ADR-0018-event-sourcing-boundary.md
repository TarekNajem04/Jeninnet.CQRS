# ADR-0018 — Event sourcing stays an integration boundary; no first-party event store

**Status:** Accepted · **Date:** 2026-12-08 · **Review:** 2027-06-30

## Context

Jeninnet.CQRS is a command/query dispatch and messaging framework. It owns handlers, pipeline
behaviors, transports, outbox/inbox delivery, deferred scheduling, sagas, and durable operational
stores. Event sourcing is a different persistence model:

- an append-only event log is the source of truth;
- aggregates are rebuilt by replaying events and snapshots;
- projections maintain read models;
- concurrency, schema evolution, event versioning, and stream retention have their own contracts;
- operational tooling must inspect streams, snapshots, rebuilds, and projection lag.

Building a first-party event store would add a new database model, migration surface, backup and
retention policy, projection runtime, and compatibility promise. It would not be a small extension
of the outbox. The outbox is delivery staging, not an aggregate event log; the saga timeline is
diagnostic history, not an event-sourced stream.

The 2026-12-06 audit found Wolverine/Marten and Dapr workflow evidence. Marten is a mature event
store and projection library; Dapr workflows are a sidecar orchestration capability. Neither is a
reason to clone an event store into this library.

## Options

| Option | Benefits | Costs / risks |
|---|---|---|
| 1. Build a first-party event store | One integrated product; full control of stream and projection contracts | New persistence model, migrations, snapshots, projection runtime, retention/backup, concurrency and schema-evolution work; large long-term ownership; duplicates provider capabilities |
| 2. Ship a Marten/Wolverine integration package | Faster path for Marten users | Couples the package set to Marten's versioning and hosting model; needs a conformance suite, migration policy, and support statement; does not help EventStoreDB or other stores |
| 3. Keep event sourcing an integration boundary | Preserves the message framework's scope; adopters choose Marten, EventStoreDB, or another store; integration events still use CQRS transports and outbox | No first-party event-store API; users own stream persistence, projections, snapshots, and rebuilds |
| 4. Treat the outbox as an event log | Reuses existing tables | The outbox is delivery staging with retries/dead letters, not an immutable aggregate history; using it as the source of truth would corrupt both concerns |

## Decision

Adopt **option 3**. Event sourcing remains an **application/integration boundary** in the 1.x line.

- Jeninnet.CQRS does not add a first-party event store, event-stream database, projection runtime,
  snapshot store, or Marten/Wolverine integration package in the 1.x line.
- Adopters may use Marten, EventStoreDB, a relational event table, or another event store as their
  aggregate persistence. They own stream identity, expected version/concurrency, snapshots,
  projection rebuilds, retention, backup, and schema evolution.
- Integration events produced by an event-sourced aggregate can be published through the existing
  `IMessageTransport`, outbox relay, inbox/idempotency, and handler pipeline. Jeninnet.CQRS moves
  those messages; it does not own the event log that produced them.
- The outbox remains delivery staging, and the saga timeline remains diagnostic history. Neither is
  an event-sourced source of truth.
- A future Marten or other event-store integration requires a new ADR and task with named adopters,
  a supported version range, a conformance suite, a migration/security owner, and a support
  statement.

## Consequences

- No package, dependency, public API, or runtime behavior change.
- The peer matrix records event sourcing/event-store support as a deliberate boundary, not a missing
  feature.
- The CQRS message pipeline remains useful for event-sourced systems: commands can be dispatched and
  integration events can be published through the existing durable outbox.
- Users must not present the outbox, inbox, or saga timeline as an event store or an audit log of
  every domain change.
- A first-party event store would be a separate product decision with its own persistence and
  support model.
- The ASP.NET Core/host and selected event-store SDKs remain outside the NativeAOT claim unless
  separately certified.

## Revisit trigger

Review by **2027-06-30**, or earlier when any of these occurs:

- two production adopters request event-sourced aggregate persistence with a named owner and a
  willingness to run a conformance suite against a supported event store;
- a maintained event-store SDK provides a stable .NET contract, supported target frameworks, and an
  AOT/trimming statement that fits the package model;
- Marten or another store offers a maintenance/support arrangement that makes a first-party
  integration sustainable;
- a peer makes event sourcing a first-party path and changes the adoption calculus;
- regulatory or audit requirements demand immutable event history as a product feature.

A request for an event-store integration must not be implemented by extending the outbox or by
renaming the saga timeline. It requires a new decision record.

## References

- `CQRS-120` event-sourcing decision
- [Outbox and inbox guide](../guides/outbox-inbox.md)
- [Sagas guide](../guides/sagas.md)
- [Transport guide](../guides/transports.md)
- [ADR-0017 at-least-once delivery](ADR-0017-at-least-once-delivery.md)
