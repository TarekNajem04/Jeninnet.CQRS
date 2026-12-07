# Jeninnet.CQRS.Transport.Redis

Redis Streams transport for the Jeninnet CQRS pipeline.

## When to use

- Use this package when Redis Streams is the broker and consumer-group delivery with pending-entry
  recovery is required.
- Do not use it for Redis Pub/Sub-only messaging, exactly-once delivery, or workloads that require
  scheduled enqueueing.

## Install

```powershell
dotnet add package Jeninnet.CQRS.Transport.Redis --version 1.0.0-preview.2
```

## Target frameworks

`netstandard2.0;net10.0;net11.0`

## Dependencies

Package references:

- `StackExchange.Redis`

## Package guide

One consumer group per handler, explicit acknowledgements, pending-entry recovery through
`XAUTOCLAIM`, and an explicit dead-letter stream. The canonical envelope, headers, payload bytes,
message version, and delivery mode are stored as Redis stream fields, so the serializer and CQRS
pipeline stay broker-neutral.

```csharp
builder.Services.AddCqrsMessageSerialization();
builder.Services.AddSingleton<IMessageTransportHandler, OrderMessageHandler>();
builder.Services.AddCqrsRedis(options => {
    options.ConnectionString = "localhost:6379";
    options.Subscriptions.Add(new RedisSubscription { MessageType = typeof(OrderPlaced) });
});
```

### Topology and semantics

- Each message type uses its naming-convention subject as the stream key. Set
  `RedisSubscription.Subject` to use an existing stream.
- Each handler gets one consumer group named `{stream}:cg:{handlerIndex}`. Every process that runs
  the same handler joins the same group, so Redis distributes new entries across its instances.
- `Send` is point-to-point: all groups receive the entry to advance their pending state, but only
  handler index 0 processes it. `Publish` fans out to every handler group.
- Groups are created at `$` (new entries only). Entries published before the first transport start
  are not backfilled; pre-create the group at `0-0` when history is required.
- Handler registration order is part of the topology. Keep the same order on every host.
- Use one stream per message type. Mapping two message types to the same stream delivers every entry
  to every handler group for that stream.

### Acknowledgements, recovery, and dead-lettering

- A successful handler acknowledges the entry with `XACK`.
- A failed handler leaves the entry pending. The consume loop periodically runs `XAUTOCLAIM` for
  entries idle longer than `ClaimIdleTime`, so a crashed instance or a transient failure is retried.
- After `MaxDeliveryAttempts`, the original payload and headers are written to `{stream}.dlq` and the
  original entry is acknowledged. The dead-letter entry carries `x-cqrs-dead-letter`,
  `x-cqrs-original-subject`, `x-cqrs-original-id`, `x-cqrs-delivery-attempts`, and
  `x-cqrs-dead-letter-reason` headers.
- Delivery is at-least-once. Keep handlers idempotent, and set `ClaimIdleTime` longer than the
  normal handler duration so another instance does not claim an in-flight entry.
- Set `EnableDeadLetter` to `false` to keep exhausted entries pending for manual inspection instead
  of writing them to the dead-letter stream.

### TLS, credentials, and topology

`ConnectionString` is parsed by StackExchange.Redis, so credentials and TLS use the standard syntax:

```csharp
options.ConnectionString = "redis.example.com:6380,user=app,password=secret,ssl=true,sslHost=redis.example.com";
options.ConfigureConnection = configuration => {
    // Configure certificate validation, protocol selection, or cluster options.
};
```

The multiplexer reconnects automatically. Startup fails when Redis cannot be reached within
`ConnectTimeout`.

### Wire contract

Each entry contains `message-id`, `message-type`, `content-type`, `payload`, `timestamp`,
`message-version`, `delivery-mode`, `subject`, optional correlation/causation/tenant/partition
fields, and caller headers prefixed with `header:`. The payload stays opaque, so claim-check
references and serializer-specific headers survive unchanged.

### Limits and AOT

- Requires Redis 6.2 or later for `XAUTOCLAIM`; Valkey and Azure Managed Redis are expected to work
  when they expose the same Streams commands.
- No Redis Pub/Sub-only mode and no exactly-once claim. Use idempotent handlers, the inbox, and the
  outbox where required.
- Stream trimming is an operator concern. Trimming entries that are still pending removes the data
  needed for recovery; trim only acknowledged history or use a dedicated retention policy.
- `ScheduledEnqueueTimeUtc` is ignored; use the scheduling package for deferred delivery.
- **Trim-clean.** `PublishTrimmed` is clean; StackExchange.Redis is not claimed as NativeAOT-certified (`scripts/aot/publish-transport-probe.ps1 -Transport REDIS`). See the [AOT transport matrix](../guides/aot.md#transport-and-store-matrix).

## Related packages

- [Jeninnet.CQRS](../packages/jeninnet-cqrs.md)
- [Jeninnet.CQRS.Transport.Nats](../packages/jeninnet-cqrs-transport-nats.md)
- [Jeninnet.CQRS.Transport.RabbitMq](../packages/jeninnet-cqrs-transport-rabbitmq.md)

## Links

- [Package index](../packages.md)
- [NuGet package](https://www.nuget.org/packages/Jeninnet.CQRS.Transport.Redis/)
- [Source](https://github.com/TarekNajem04/Jeninnet.CQRS/tree/main/src/Jeninnet.CQRS.Transport.Redis)
- [Package README](https://github.com/TarekNajem04/Jeninnet.CQRS/blob/main/src/Jeninnet.CQRS.Transport.Redis/README.md)
- [API reference](xref:Jeninnet.CQRS)
- [Release notes](../releases/v1.0.0-preview.2.md)
