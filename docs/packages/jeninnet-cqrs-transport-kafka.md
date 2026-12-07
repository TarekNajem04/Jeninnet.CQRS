# Jeninnet.CQRS.Transport.Kafka

Kafka transport for the Jeninnet CQRS pipeline.

## When to use

- Use this package when messages must cross a process boundary using this transport provider.
- Do not use it for in-process-only dispatch; the core broker is enough for that. Do not mix transport concerns into domain handlers.

## Install

```powershell
dotnet add package Jeninnet.CQRS.Transport.Kafka --version 1.0.0-preview.2
```

## Target frameworks

`netstandard2.0;net10.0;net11.0`

## Dependencies

Package references:

- `Confluent.Kafka`

## Package guide

Kafka transport for `Jeninnet.CQRS`: topic-per-message-type, keyed partitioning, consumer groups,
and manual offset commits after handler success.

```csharp
builder.Services.AddCqrsMessageSerialization();
builder.Services.AddSingleton<IMessageTransportHandler, OrderMessageHandler>();
builder.Services.AddCqrsKafka(options => {
    options.BootstrapServers = "kafka:9092";
    options.ConsumerGroup = "orders";
    options.Subscriptions.Add(new KafkaSubscription { MessageType = typeof(OrderCreated) });
});

await transport.PublishAsync(new OrderCreated(id), new TransportMessageOptions {
    PartitionKey = orderId, // same key => same partition => ordered
});
```

`AddCqrsKafka` selects `CqrsTransportMode.External`, registers the transport, and adds a hosted
service that owns producer/consumer lifetime. User registrations made before it win (`TryAdd`).

## Topics and partitioning

The topic name comes from `TransportNamingConvention` (`cqrs.{full-name}`) and can be overridden
per subscription. Topics are created on start when missing (`EnsureTopics`, partitions
`NumPartitions`, replication factor). The producer key is `PartitionKey`, falling back to the
tenant id and then the message id; a stable key keeps one aggregate's messages on one partition,
and one consumer per group processes them in order. Consumer groups are named
`{ConsumerGroup}` for one handler and `{ConsumerGroup}.{index}` for additional handlers, so
`Publish` fans out and `Send` is handled by the first group only.

## Delivery semantics

`EnableAutoCommit` and `EnableAutoOffsetStore` are off. The consumer commits only after the
handler returns; a failed handler seeks back to the same offset and retries after
`HandlerFailureDelay`, leaving the offset uncommitted so a restart also redelivers it. This is
at-least-once. **Exactly-once transactions and Kafka Streams are out of scope** (revisit when a
transactional outbox/handler resource can join the Kafka transaction). Producer idempotence is on
by default to avoid duplicate retries per partition, not to promise exactly-once handler effects.

## Options

| Option | Default | Purpose |
|---|---|---|
| `BootstrapServers` | `localhost:9092` | Broker endpoint |
| `ConsumerGroup` | `cqrs` | Base consumer-group id |
| `ClientId` | `null` | Broker-visible client id |
| `EnsureTopics` | `true` | Create missing topics on start |
| `NumPartitions` | `3` | Topic partition count |
| `ReplicationFactor` | `1` | Topic replication factor |
| `EnableIdempotence` | `true` | Producer idempotence |
| `HandlerFailureDelay` | `500ms` | Retry pacing after a handler failure |

## Tests and frameworks

The package targets `net10.0`/`net11.0` because core does; the `netstandard2.0` asset arrives with
`CQRS-53`. Integration tests use Testcontainers with
a Kafka container image and the shared `Jeninnet.CQRS.Transport.Contracts` suite, including
manual-commit/redelivery and per-key ordering tests. Tests become inconclusive when Docker is
unavailable; CI runs them against a real broker.

### AOT and trimming

- **Trim-clean.** `PublishTrimmed` is clean; Confluent.Kafka is not claimed as NativeAOT-certified (`scripts/aot/publish-transport-probe.ps1 -Transport KAFKA`). See the [AOT transport matrix](../guides/aot.md#transport-and-store-matrix).

## Related packages

- [Jeninnet.CQRS](../packages/jeninnet-cqrs.md)
- [Jeninnet.CQRS.Contracts](../packages/jeninnet-cqrs-contracts.md)
- [Jeninnet.CQRS.Diagnostics](../packages/jeninnet-cqrs-diagnostics.md)

## Links

- [Package index](../packages.md)
- [NuGet package](https://www.nuget.org/packages/Jeninnet.CQRS.Transport.Kafka/)
- [Source](https://github.com/TarekNajem04/Jeninnet.CQRS/tree/main/src/Jeninnet.CQRS.Transport.Kafka)
- [Package README](https://github.com/TarekNajem04/Jeninnet.CQRS/blob/main/src/Jeninnet.CQRS.Transport.Kafka/README.md)
- [API reference](xref:Jeninnet.CQRS)
- [Release notes](../releases/v1.0.0-preview.2.md)
