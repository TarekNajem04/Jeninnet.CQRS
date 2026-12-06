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
- `Jeninnet.CQRS.Transport.Grpc`
- `Jeninnet.CQRS.Transport.Http`
- `Jeninnet.CQRS.Transport.SignalR`

## Typical setup

```csharp
builder.Services.AddCqrsMessageSerialization();
builder.Services.AddSingleton<IMessageTransportHandler, OrderMessageHandler>();
// then AddCqrs<Provider>(...) for the selected transport
```

## Verification

- Publish/send a message.
- Confirm the handler receives the expected envelope/payload.
- Confirm failure handling (retry/dead-letter/visibility) matches the provider contract.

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
