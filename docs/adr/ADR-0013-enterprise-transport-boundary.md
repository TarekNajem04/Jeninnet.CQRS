# ADR-0013 — Enterprise transports stay provider integration boundaries

**Status:** Accepted · **Date:** 2026-12-07 · **Review:** 2027-06-30

## Context

The 2026-12-06 peer audit left ActiveMQ/Artemis, Apache Pulsar, IBM MQ, Solace, and MSMQ as
unowned transport rows. Jeninnet.CQRS already ships a broad first-party transport set plus the
in-memory transport and multi-transport riders. Each first-party transport owns connection
lifecycle, topology, retry, dead-letter behavior, credentials, target frameworks, tests, and a
support statement.

The remaining transports differ sharply:

- ActiveMQ/Artemis and Pulsar have open-source .NET clients but no Jeninnet conformance suite,
  topology contract, or proven AOT story.
- IBM MQ and Solace are commercial products with vendor SDKs, licensing, and support terms that
  the project cannot absorb by adding a package.
- MSMQ is a Windows-only legacy queue with no supported cross-platform or cloud path.

Shipping all five as first-party packages would multiply maintenance and support surface without
demand evidence. Shipping none without recording the decision would leave the peer matrix and user
expectations ambiguous. No provider SDK is referenced or version-pinned by this repository; the
peer evidence is capability-level.

## Options

| Option | Benefits | Costs / risks |
|---|---|---|
| 1. Ship first-party packages for all five | Maximum transport coverage; one documented installation path | Five SDK lifecycles, commercial licence review, test infrastructure, AOT/trimming work, security response, and an implied support commitment |
| 2. Ship ActiveMQ/Artemis and Pulsar first-party; integrate the rest | Covers the most likely open-source demand while keeping commercial products at the boundary | Two new packages still need conformance suites, topology contracts, and long-term ownership; demand is unproven |
| 3. Keep all five as provider integration boundaries | Preserves the transport abstraction and the supported package set; no unowned SDKs | Users must own the provider adapter; no first-party installation or support story for these brokers |

## Decision

Adopt **option 3**. Jeninnet.CQRS will not add first-party packages for ActiveMQ/Artemis, Apache
Pulsar, IBM MQ, Solace, or MSMQ in the 1.x line.

`IMessageTransport`, `IMessageTransportHandler`, the receive pipeline, and the outbox relay remain
the integration seam. An application, community package, or vendor SDK adapter may implement those
contracts; it owns the provider dependency, topology, credentials, retry mapping, tests, and
support. The first-party transport set stays:

- RabbitMQ, Kafka, Azure Service Bus, AWS SQS/SNS, MQTT, NATS JetStream, Redis Streams,
  Google Pub/Sub, gRPC, HTTP, and SignalR;
- the in-memory transport for tests and local development;
- multi-transport riders for composing existing transports.

This decision does not claim feature-for-feature parity with the excluded brokers and does not
create a commercial partnership or support commitment.

### Disposition per transport

| Transport | Disposition | Rationale | Revisit |
|---|---|---|---|
| ActiveMQ/Artemis | **Integrate** | An adapter can use Apache.NMS or AMQP 1.0, but no maintained Jeninnet topology/retry conformance suite exists | 2027-06-30, or two production adopter requests with a maintained client and passing conformance plan |
| Apache Pulsar | **Integrate** | DotPulsar is a viable client, but the provider lifecycle, subscription types, and AOT story are not covered by the shared transport contract | 2027-06-30, or two production adopter requests with a conformance plan |
| IBM MQ | **Boundary** | Commercial IBM MQ .NET client, licensing, platform support, and operational cost stay with the application or vendor adapter | 2027-06-30, or an IBM-supported redistribution/support agreement plus demand evidence |
| Solace | **Boundary** | Vendor SDK and commercial support terms; no portable topology contract is proven | 2027-06-30, or a Solace-supported adapter with conformance evidence |
| MSMQ | **Boundary (no-go)** | Windows-only legacy queue; no supported cross-platform, container, cloud, or AOT path | 2027-06-30 demand check only; no first-party package is expected unless Microsoft ships supported cross-platform MSMQ |

## Consequences

- This ADR adds no package and no runtime behavior; the supported package set is documented by the
  package index and grows only through separate transport decisions.
- The peer matrix records these transport rows as deliberate boundaries (`—`), not as missing
  first-party work.
- Users who need one of these brokers can still adopt Jeninnet.CQRS by writing a transport adapter.
  The adapter is application or vendor code, not a supported Jeninnet package.
- The supported first-party transports keep their existing topology, retry, dead-letter, and AOT
  statements. This ADR does not weaken them.
- A future first-party package requires a new decision record and task with named adopters, a
  maintained client, a shared-contract conformance suite, a security-response owner, and a support
  statement.
- Verification is documentation-only: the ADR registry, table of contents, transport guide, and
  roadmap link must agree. No code or package test is added by this decision.

## Revisit trigger

Review by **2027-06-30**, or earlier when any of these occurs:

- two production adopter requests arrive with a named owner and a willingness to run the shared
  transport contract tests;
- a provider ships a maintained .NET client with supported target frameworks and an AOT/trimming
  statement;
- a security advisory, licence change, or vendor support change alters the cost of integration;
- a peer makes one of these transports a first-party path and changes the adoption calculus.

MSMQ has no date-based first-party review because the platform boundary is structural. Reopen it
only if Microsoft provides a supported cross-platform MSMQ client; otherwise keep it a documented
integration boundary.

## References

- `CQRS-137` enterprise transport boundary decision
- [Transport guide](../guides/transports.md)
- [Package index](../packages.md)
- [ADR-0007](ADR-0007-gcs-claim-check-deferred.md) and
  [ADR-0008](ADR-0008-cold-storage-export-deferred.md) for the deferred-provider pattern
