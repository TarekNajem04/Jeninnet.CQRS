# Jeninnet.CQRS.Transport.Nats

NATS JetStream transport for the Jeninnet CQRS pipeline.

## When to use

- Use this package when NATS JetStream is the broker and durable stream/consumer delivery is
  required.
- Do not use it for Core NATS-only messaging without JetStream durability; the transport rejects
  that topology by design.

## Install

```powershell
dotnet add package Jeninnet.CQRS.Transport.Nats --version 1.0.0-preview.2
```

## Target frameworks

`netstandard2.0;net10.0;net11.0`

## Dependencies

Package references:

- `NATS.Client.JetStream`

## Package guide

NATS JetStream transport for `Jeninnet.CQRS`: durable streams, durable pull consumers, explicit
acks, delayed redelivery, and a dead-letter subject.

```csharp
builder.Services.AddCqrsMessageSerialization();
builder.Services.AddSingleton<IMessageTransportHandler, OrderMessageHandler>();
builder.Services.AddCqrsNats(options => {
    options.Url = "nats://localhost:4222";
    options.Subscriptions.Add(new NatsSubscription { MessageType = typeof(OrderPlaced) });
});
```

### Topology

- Each consumed message type gets a JetStream stream named from its subject (dots and wildcards
  become underscores).
- The stream stores the message subject and its dead-letter subject (`{subject}.dlq`).
- Each registered `IMessageTransportHandler` gets one durable consumer per subscription. Publish
  fans out to every handler; send is handled by the first handler only.
- `TransportNamingConvention` supplies the default subject; set `NatsSubscription.Subject` to use
  an existing subject.

### Delivery semantics

- The handler runs before `AckAsync`; an unacknowledged message is redelivered after `AckWait` or
  after a crash.
- A handler failure naks the message with `NakDelay`; it is retried until
  `MaxDeliveryAttempts`.
- At the limit the original payload is published to `{subject}.dlq` with the original headers plus
  `x-cqrs-dead-letter`, `x-cqrs-original-subject`, `x-cqrs-dead-letter-reason`, and
  `x-cqrs-delivery-attempts`, then the original delivery is terminated.
- Delivery is at-least-once, not exactly-once. Consumers must be idempotent.

### Security

`NatsTransportOptions` supports user/password, token, credentials file, or NKey file
authentication; `UseTls` to require TLS; `CaFile`, `CertBundleFile`/password; and
`AllowInsecureTls` for controlled test environments. TLS modes follow the official client:
opportunistic by default, required when `UseTls` is set.

### Tests and limits

- Unit tests cover naming, the redelivery/dead-letter decision, options validation, and DI; they
  do not require Docker.
- Integration tests use a `nats:2.11` Testcontainers instance with JetStream and become
  inconclusive when Docker is unavailable.
- The transport uses JetStream only; there is no Core NATS-only mode without durability.
- Stream and consumer creation is automatic by default; set `CreateStreams = false` when the
  topology is managed externally.
- Not every NATS client/provider feature is wrapped; use `NatsTransportOptions` for the supported
  connection surface.

### AOT and trimming

- **Certified.** Native AOT publish and run are clean (`scripts/aot/publish-transport-probe.ps1 -Transport NATS -Aot -Run`). See the [AOT transport matrix](../guides/aot.md#transport-and-store-matrix).

## Related packages

- [Jeninnet.CQRS](../packages/jeninnet-cqrs.md)
- [Jeninnet.CQRS.Transport.Kafka](../packages/jeninnet-cqrs-transport-kafka.md)
- [Jeninnet.CQRS.Transport.RabbitMq](../packages/jeninnet-cqrs-transport-rabbitmq.md)

## Links

- [Package index](../packages.md)
- [NuGet package](https://www.nuget.org/packages/Jeninnet.CQRS.Transport.Nats/)
- [Source](https://github.com/TarekNajem04/Jeninnet.CQRS/tree/main/src/Jeninnet.CQRS.Transport.Nats)
- [Package README](https://github.com/TarekNajem04/Jeninnet.CQRS/blob/main/src/Jeninnet.CQRS.Transport.Nats/README.md)
- [API reference](xref:Jeninnet.CQRS)
- [Release notes](../releases/v1.0.0-preview.2.md)
