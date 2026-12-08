# Jeninnet.CQRS.Transport.Kafka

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
and one consumer per group processes them in order. Consumer groups are always named
`{ConsumerGroup}.{index}`; the index is stable when handlers are added or removed, so the group
never replays the topic from the earliest offset because of a deployment. `Publish` fans out and
`Send` is handled by the first group only.

## Delivery semantics

`EnableAutoCommit` and `EnableAutoOffsetStore` are off. The consumer commits only after the
handler returns; a failed handler seeks back to the same offset and retries after
`HandlerFailureDelay`, leaving the offset uncommitted so a restart also redelivers it. After
`MaxHandlerAttempts` (default 10) the record is produced to `{topic}.dlq`
(`DeadLetterTopicSuffix`) with an `x-cqrs-dead-letter-reason` header and its offset is committed,
so a poison record cannot block the partition forever. This is at-least-once. **Exactly-once transactions and Kafka Streams are out of scope** (revisit when a
transactional outbox/handler resource can join the Kafka transaction). Producer idempotence is on
by default to avoid duplicate retries per partition, not to promise exactly-once handler effects.

## Batch consumers

Implement `IMessageBatchTransportHandler` and register it with `AddCqrsBatchConsumer<T>()` to let
one transaction amortize several records. The consumer collects up to `MaxBatchSize` records or
waits `BatchTimeout`, whichever comes first, then calls the handler once:

```csharp
public sealed class OrderBatchHandler : IMessageBatchTransportHandler {
    public BatchReceiveOptions BatchOptions { get; } = new() {
        MaxBatchSize = 64,
        BatchTimeout = TimeSpan.FromMilliseconds(250),
    };

    public Task<TransportBatchResult> HandleBatchAsync(TransportBatch batch, CancellationToken ct) {
        // Handle batch.Envelopes in order and return one result per envelope.
        return Task.FromResult(TransportBatchResult.AllSucceeded(batch.Count));
    }
}

services.AddCqrsBatchConsumer<OrderBatchHandler>();
services.AddCqrsKafka(options => options.Subscriptions.Add(
    new KafkaSubscription { MessageType = typeof(OrderCreated) }));
```

Kafka commits only the contiguous successful prefix per partition, then seeks to the first failed
offset. A failed item and later items in that partition replay; earlier successes do not. This is
Kafka's cumulative-offset contract, not per-message acknowledgement, and it is still at-least-once.
After `MaxHandlerAttempts` failed batches, the failed records are produced to `{topic}.dlq` with a
`BatchHandlerFailure` reason and the batch offsets are committed, so a poison batch cannot block the
partition forever.
`BatchReceiveOptions.Retry` is ignored by this adapter because the broker's offset retry is
authoritative. Batch handlers receive raw envelopes; receive filters, middleware, and consume
observers stay on the single-message path. Keep the single-message handler when per-message
latency or independent retry matters more than throughput.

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
| `MaxHandlerAttempts` | `10` | Attempts before a record is dead-lettered |
| `DeadLetterTopicSuffix` | `.dlq` | Suffix for the dead-letter topic |

## Tests and frameworks

The package targets `netstandard2.0`, `net10.0`, and `net11.0`. Integration tests use
Testcontainers with a Kafka container image and the shared
`Jeninnet.CQRS.Transport.Contracts` suite, including manual-commit/redelivery, per-key ordering,
and bounded-batch tests. Tests become inconclusive when Docker is unavailable; CI runs them
against a real broker.

## AOT and trimming

- **Trim-clean.** `PublishTrimmed` is clean; Confluent.Kafka is not claimed as NativeAOT-certified (`scripts/aot/publish-transport-probe.ps1 -Transport KAFKA`). See the [AOT transport matrix](https://github.com/TarekNajem04/Jeninnet.CQRS/blob/main/docs/guides/aot.md#transport-and-store-matrix).
