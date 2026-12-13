# Transports

## Problem

Move CQRS messages across process boundaries using a broker or transport without coupling handlers to provider SDKs.

## Packages

Pick one transport provider:

- `Jeninnet.CQRS.Transport.RabbitMq`
- `Jeninnet.CQRS.Transport.Kafka`
- `Jeninnet.CQRS.Transport.AzureServiceBus`
- `Jeninnet.CQRS.Transport.Aws`
- `Jeninnet.CQRS.Transport.Mqtt`
- `Jeninnet.CQRS.Transport.Nats`
- `Jeninnet.CQRS.Transport.Redis`
- `Jeninnet.CQRS.Transport.GooglePubSub`
- `Jeninnet.CQRS.Transport.SqlServer`
- `Jeninnet.CQRS.Transport.PostgreSql`
- `Jeninnet.CQRS.Transport.AzureStorageQueues`
- `Jeninnet.CQRS.Transport.Grpc`
- `Jeninnet.CQRS.Transport.Http`
- `Jeninnet.CQRS.Transport.SignalR`

> **MQTT reach:** `Jeninnet.CQRS.Transport.Mqtt` is modern-only (`net10.0`/`net11.0`) since
> `1.0.0-preview.3` and uses MQTTnet 5. Legacy `netstandard2.0`/`net462` consumers pin
> `1.0.0-preview.2` or implement a custom `IMessageTransport`
> ([ADR-0011](../adr/ADR-0011-mqttnet-5-modern-tfm.md)).

## Typical setup

```csharp
builder.Services.AddCqrsMessageSerialization();
builder.Services.AddSingleton<IMessageTransportHandler, OrderMessageHandler>();
// then AddCqrs<Provider>(...) for the selected transport

// SQL-backed queues (application-owned schema):
builder.Services.AddCqrsSqlServer(options => {
    options.ConnectionString = connectionString;
    options.QueuePrefix = "orders";
});

// PostgreSQL:
builder.Services.AddCqrsPostgreSql(options => {
    options.ConnectionString = connectionString;
    options.QueuePrefix = "orders";
});

// Azure Storage Queues:
builder.Services.AddCqrsAzureStorageQueues(options => {
    options.ConnectionString = connectionString;
    options.QueuePrefix = "orders";
});
```

## Verification

- Publish/send a message.
- Confirm the handler receives the expected envelope/payload.
- Confirm failure handling (retry/dead-letter/visibility) matches the provider contract.

## Batch consumers

Batch consumption is opt-in and transport-neutral. Implement `IMessageBatchTransportHandler` when
high volume justifies amortizing a transaction, database round trip, or deserialization setup
across several envelopes:

```csharp
public sealed class OrderBatchHandler : IMessageBatchTransportHandler {
    public BatchReceiveOptions BatchOptions { get; } = new() {
        MaxBatchSize = 64,
        BatchTimeout = TimeSpan.FromMilliseconds(250),
        Retry = new EndpointRetryPolicy { MaxAttempts = 3, Delay = TimeSpan.FromSeconds(1) },
    };

    public async Task<TransportBatchResult> HandleBatchAsync(
        TransportBatch batch,
        CancellationToken cancellationToken) {
        // One transaction over the whole batch; collect per-envelope outcomes.
        var results = new TransportBatchItemResult[batch.Count];
        for (var index = 0; index < batch.Count; index++) {
            // ... handle batch.Envelopes[index] ...
            results[index] = TransportBatchItemResult.Success(index);
        }
        return TransportBatchResult.Create(results);
    }
}

services.AddCqrsBatchConsumer<OrderBatchHandler>();
```

- `MaxBatchSize` bounds memory and transaction size; `BatchTimeout` bounds the latency added while
  a batch fills. Both are validated when the transport starts.
- Return exactly one result per envelope. Returning a failure for one item lets the transport retry
  or dead-letter that item without replaying the successful prefix.
- The default single-message path is unchanged. A batch handler is appropriate for independent
  messages that can share a transaction and tolerate a short fill window; it is the wrong tool for
  long-running per-message work or strict low-latency request/reply.
- The in-memory transport preserves enqueue order, retries only failed items up to
  `BatchReceiveOptions.Retry`, and records exhausted failures in `IDeadLetterStore` when one is
  registered. Without a store, `InMemoryTransport.BatchItemFaulted` is the last observation point.
- Kafka collects up to the maximum or timeout, calls the handler once, commits the contiguous
  successful prefix per partition, and seeks to the first failed offset. The failed item and later
  items in that partition replay; earlier successful items do not. Kafka's offset retry is
  authoritative, so `BatchReceiveOptions.Retry` is not applied in-process by that adapter.
- Batching changes acknowledgement granularity, not delivery guarantees: it is still at-least-once,
  never exactly-once. Providers with cumulative offsets cannot acknowledge past a hole.
- Batch handlers receive raw envelopes. Receive filters, consumer middleware, and consume
  observers stay on the single-message path; wrap a single handler with `BatchTransportHandler`
  and pass `ReceiveFilterPipeline` when those per-envelope behaviors are required.

`BatchTransportHandler` exposes a batch consumer to transports whose consumer list is typed as
`IMessageTransportHandler`. It can also wrap an existing single-message handler so the transport
batches delivery while the handler still processes one envelope at a time; pass the shared
`ReceiveFilterPipeline` to preserve endpoint filters, retry, and consumption timeout:

```csharp
services.AddSingleton<IMessageTransportHandler>(sp => new BatchTransportHandler(
    sp.GetRequiredService<OrderMessageHandler>(),
    new BatchReceiveOptions { MaxBatchSize = 32, BatchTimeout = TimeSpan.FromMilliseconds(100) },
    sp.GetService<ReceiveFilterPipeline>()));
```

## Limits and notes

- Most broker transports are at-least-once; combine with idempotency.
- Broker-specific topology, ordering, and auth are documented on the provider package page.
- NATS JetStream uses durable streams and consumers; a handler failure is naked and eventually
  dead-lettered to `{subject}.dlq`.
- Redis Streams uses one consumer group per handler; failed entries stay pending and are recovered
  with `XAUTOCLAIM` after `ClaimIdleTime`, then dead-lettered to `{stream}.dlq` after the configured
  attempt limit.
- Google Pub/Sub uses one subscription per handler; failed messages are nacked and forwarded to
  `{topic}-dlq` by the native dead-letter policy after the configured attempt limit.
- gRPC server-streaming delivery is at-most-once after a message is written; pair it with the
  outbox/inbox and idempotent handlers when redelivery is required.
- Docker/emulator-backed integration tests may be inconclusive when the environment is unavailable.
- SQL Server/PostgreSQL queues are polling transports: they fit teams that already operate the
  database, but row locks and polling are not a high-throughput broker. The application owns the
  schema; `EnsureSchema` is for tests/local development only. Delivery is at-least-once.
- Azure Storage Queues has a 64 KiB encoded message limit (48 KiB raw envelope here), no native
  publish/subscribe fan-out, and dequeue-count poison handling. Use Azure Service Bus for ordered or
  high-throughput Azure messaging.
- ActiveMQ/Artemis, Apache Pulsar, IBM MQ, Solace, and MSMQ are provider integration boundaries, not
  first-party transport packages; see [ADR-0013](../adr/ADR-0013-enterprise-transport-boundary.md).
- Dapr pub/sub is a sidecar and application integration boundary, not a first-party transport. The
  application owns the sidecar, component configuration, subscriptions, credentials, retries, and
  dead-letter policy; use `IMessageTransport` for a custom adapter or call the Dapr API directly and
  dispatch into CQRS. See [ADR-0014](../adr/ADR-0014-dapr-sidecar-boundary.md).
- Handler-level authorization stays host-owned: the endpoint package carries authorization metadata,
  but the dispatcher does not enforce policies. TTL/priority stay provider-specific, and
  multi-region/geo-replication stays a deployment boundary. See
  [ADR-0015](../adr/ADR-0015-host-boundaries.md).
- Export the message/topology contract with `jeninnet-cqrs schema export --format asyncapi`; see the
  [schema registry](schema-registry.md) for the deterministic drift gate.

## Links

- [Package index](../packages.md)
- [RabbitMQ](../packages/jeninnet-cqrs-transport-rabbitmq.md)
- [Kafka](../packages/jeninnet-cqrs-transport-kafka.md)
- [Azure Service Bus](../packages/jeninnet-cqrs-transport-azureservicebus.md)
- [AWS](../packages/jeninnet-cqrs-transport-aws.md)
- [MQTT](../packages/jeninnet-cqrs-transport-mqtt.md)
- [NATS JetStream](../packages/jeninnet-cqrs-transport-nats.md)
- [Redis Streams](../packages/jeninnet-cqrs-transport-redis.md)
- [Google Pub/Sub](../packages/jeninnet-cqrs-transport-googlepubsub.md)
- [gRPC](../packages/jeninnet-cqrs-transport-grpc.md)
- [HTTP](../packages/jeninnet-cqrs-transport-http.md)
- [SignalR](../packages/jeninnet-cqrs-transport-signalr.md)
- [SQL Server](../packages/jeninnet-cqrs-transport-sqlserver.md)
- [PostgreSQL](../packages/jeninnet-cqrs-transport-postgresql.md)
- [Azure Storage Queues](../packages/jeninnet-cqrs-transport-azurestoragequeues.md)
- [ADR-0013 enterprise transport boundary](../adr/ADR-0013-enterprise-transport-boundary.md)
- [ADR-0014 Dapr sidecar boundary](../adr/ADR-0014-dapr-sidecar-boundary.md)
- [ADR-0015 host boundaries](../adr/ADR-0015-host-boundaries.md)
