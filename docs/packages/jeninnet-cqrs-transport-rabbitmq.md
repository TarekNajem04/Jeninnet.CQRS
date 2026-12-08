# Jeninnet.CQRS.Transport.RabbitMq

RabbitMQ transport for the Jeninnet CQRS pipeline.

## When to use

- Use this package when messages must cross a process boundary using this transport provider.
- Do not use it for in-process-only dispatch; the core broker is enough for that. Do not mix transport concerns into domain handlers.

## Install

```powershell
dotnet add package Jeninnet.CQRS.Transport.RabbitMq --version 1.0.0-preview.2
```

## Target frameworks

`netstandard2.0;net10.0;net11.0`

## Dependencies

Package references:

- `RabbitMQ.Client`

## Package guide

RabbitMQ transport for `Jeninnet.CQRS`: the same handlers across processes with AMQP topology,
while the broker-free path stays intact.

```csharp
builder.Services.AddCqrsMessageSerialization();
builder.Services.AddSingleton<IMessageTransportHandler, OrderMessageHandler>();
builder.Services.AddCqrsRabbitMq(options => {
    options.HostName = "rabbitmq";
    options.UserName = "app";
    options.Password = "secret";
    options.Subscriptions.Add(new RabbitMqSubscription { MessageType = typeof(OrderCreated) });
});
```

`AddCqrsRabbitMq` selects `CqrsTransportMode.External`, registers the transport, and adds a hosted
service that owns its lifetime. User registrations made before it win (`TryAdd`).

## Topology

- One **fan-out exchange per message type**, named by `TransportNamingConvention`
  (`cqrs.{full-name}`).
- One **durable queue per consumer endpoint**; with multiple handlers, the first uses the base
  queue and the rest use `{base}.{index}` so `Send` remains point-to-point and `Publish` fans out.
- A **direct dead-letter exchange** `{exchange}.dlx` and queue `{queue}.dlq` per queue. A handler
  failure rejects without requeue, so the poison message lands in the DLQ.
- `UseQuorumQueues = true` adds `x-queue-type=quorum`; queues stay durable and non-exclusive.

`SendAsync` publishes through the default exchange to the queue; `PublishAsync` goes through the
type exchange. Both use `mandatory: true`.

## Confirms, outages, reconnection

Publisher confirms are enabled by default (`PublisherConfirms = true`) with confirm tracking:
`BasicPublishAsync` throws `PublishException` on a nack or unroutable message. A broker outage
therefore fails the publish instead of losing the row; the outbox relay (CQRS-47) leaves it
pending and retries.

The transport owns reconnection: `AutomaticRecoveryEnabled` is disabled and an exponential
backoff loop (`ReconnectDelay`, `MaxReconnectDelay`) rebuilds the connection, topology, and
consumers after a broker restart or a broker-side channel failure (404/406), without restarting
the host. Publishes during the outage throw
`InvalidOperationException`; the relay decides when to retry. Delivery is at-least-once: the
consumer acks only after the handler succeeds, and an unacked message is redelivered.

## Options

| Option | Default | Purpose |
|---|---|---|
| `HostName` / `Port` | `localhost` / `5672` | Broker endpoint |
| `UserName` / `Password` / `VirtualHost` | `guest` / `guest` / `/` | Credentials |
| `Durable` | `true` | Durable exchanges/queues and persistent messages |
| `EnableDeadLetter` | `true` | Declare DLX/DLQ per queue |
| `UseQuorumQueues` | `false` | Quorum queue type |
| `PublisherConfirms` | `true` | Wait for confirm/nack on publish |
| `PrefetchCount` | `16` | Consumer QoS |
| `ConsumerDispatchConcurrency` | `1` | Ordered by default; higher values call handlers concurrently |
| `ExchangeType` | `fanout` | Exchange type for message exchanges |
| `ReconnectDelay` / `MaxReconnectDelay` | `1s` / `30s` | Exponential backoff bounds |

## Tests and frameworks

The package targets `net10.0` and `net11.0` because core does; the `netstandard2.0` asset arrives
with `CQRS-53` (RabbitMQ.Client already supports it). Integration tests use Testcontainers with
`rabbitmq:4.2-management` and the shared `Jeninnet.CQRS.Transport.Contracts` suite. They skip with
an inconclusive result when Docker is unavailable; CI runs them against a real broker and also
restarts the broker application to prove consumption resumes.

### AOT and trimming

- **Documented exception.** The probe reports core default JSON serializer and receive-pipeline type-resolution warnings; use a source-generated serializer and avoid endpoint filters (`scripts/aot/publish-transport-probe.ps1 -Transport RABBITMQ -AllowWarnings`). See the [AOT transport matrix](../guides/aot.md#transport-and-store-matrix).

## Related packages

- [Jeninnet.CQRS](../packages/jeninnet-cqrs.md)
- [Jeninnet.CQRS.Contracts](../packages/jeninnet-cqrs-contracts.md)
- [Jeninnet.CQRS.Diagnostics](../packages/jeninnet-cqrs-diagnostics.md)

## Links

- [Package index](../packages.md)
- [NuGet package](https://www.nuget.org/packages/Jeninnet.CQRS.Transport.RabbitMq/)
- [Source](https://github.com/TarekNajem04/Jeninnet.CQRS/tree/main/src/Jeninnet.CQRS.Transport.RabbitMq)
- [Package README](https://github.com/TarekNajem04/Jeninnet.CQRS/blob/main/src/Jeninnet.CQRS.Transport.RabbitMq/README.md)
- [API reference](xref:Jeninnet.CQRS)
- [Release notes](../releases/v1.0.0-preview.2.md)
