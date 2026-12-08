# Jeninnet.CQRS.Transport.GooglePubSub

Google Cloud Pub/Sub transport for the Jeninnet CQRS pipeline.

## When to use

- Use this package when Google Cloud Pub/Sub is the broker and native ordering/dead-letter
  subscriptions are required.
- Do not use it for exactly-once delivery or when the topology must avoid Google Cloud resources.

## Install

```powershell
dotnet add package Jeninnet.CQRS.Transport.GooglePubSub --version 1.0.0-preview.2
```

## Target frameworks

`netstandard2.0;net10.0;net11.0`

## Dependencies

Package references:

- `Google.Cloud.PubSub.V1`

## Package guide

One subscription per handler, pull delivery, explicit acknowledgements, ordering keys, and native
dead-letter topics. The canonical envelope, headers, payload bytes, message version, and delivery
mode are stored as Pub/Sub message data and attributes, so the serializer and CQRS pipeline stay
broker-neutral.

```csharp
builder.Services.AddCqrsMessageSerialization();
builder.Services.AddSingleton<IMessageTransportHandler, OrderMessageHandler>();
builder.Services.AddCqrsGooglePubSub(options => {
    options.ProjectId = "my-project";
    options.Subscriptions.Add(new GooglePubSubSubscription { MessageType = typeof(OrderPlaced) });
});
```

### Topology and semantics

- Each message type uses its naming-convention subject as the topic id. Set
  `GooglePubSubSubscription.Subject` to use an existing topic.
- Each handler gets one subscription named `{topic}-sub-{handlerIndex}`. Every host that runs the
  same handler joins the same subscription, so Pub/Sub distributes messages across its instances.
- `Send` is point-to-point: each subscription receives the message to advance its state, but only
  handler index 0 processes it. `Publish` fans out to every handler subscription.
- The transport creates topics and subscriptions by default. Set
  `GooglePubSubTransportOptions.CreateTopology` to `false` when Terraform or another provisioner
  owns them.
- Handler registration order is part of the topology. Keep the same order on every host.

### Acknowledgements, ordering, and dead-lettering

- A successful handler acknowledges the message. A failed handler sets the acknowledgement deadline
  to zero, so Pub/Sub redelivers it; delivery is at-least-once.
- The relay does not extend the acknowledgement deadline while a handler runs. Keep the handler
  within the subscription's `AckDeadlineSeconds` (10–600 s) or use a subscription with the maximum
  deadline for long handlers; extending the deadline before a nack prevents the Pub/Sub emulator
  from redelivering the failed delivery (verified with 60 s and 600 s), so the extension is
  deliberately absent. Streaming pull with automatic lease management is the follow-up path for
  workloads that cannot bound their handler duration.
- `EnableMessageOrdering` enables ordering on the subscription. The envelope partition key becomes
  the Pub/Sub ordering key; messages without a partition key are unordered.
- When `EnableDeadLetter` is true, the subscription configures a native dead-letter policy that sends
  exhausted messages to `{topic}-dlq` after `MaxDeliveryAttempts` (5 through 100). Create a separate
  subscription on the dead-letter topic to inspect or replay them.
- Production dead-lettering requires the Pub/Sub service agent to have publisher access to the
  dead-letter topic and subscriber access to the subscription; grant those roles on the project.
- Existing subscriptions are reused without being updated. Change acknowledgement, ordering, or
  dead-letter settings through your provisioner and recreate the subscription if needed.
- Pin `ProjectId` and use one stable naming prefix per environment; Pub/Sub ids are project-wide.

### Credentials and emulator

Default application credentials are used when no credential is configured. A service-account file
or JSON can be supplied explicitly:

```csharp
options.CredentialsPath = "/run/secrets/pubsub-service-account.json";
// or
options.JsonCredentials = json;
```

For local development, point `EmulatorHost` at the emulator (`localhost:8085`) or set the standard
`PUBSUB_EMULATOR_HOST` environment variable and leave `EmulatorHost` empty. The transport uses
insecure HTTP/2 for an explicit emulator host and detects the standard environment variable
otherwise.

The integration suite starts the emulator with Testcontainers, or uses an external
`PUBSUB_EMULATOR_HOST`, and covers the shared transport contract, redelivery, and native
dead-letter forwarding.

### Wire contract

Each message carries the envelope payload as `Data` and the metadata as attributes:
`message-id`, `message-type`, `content-type`, `message-version`, `x-cqrs-delivery-mode`, the
correlation/causation/tenant/partition headers, and all caller headers. The payload stays opaque, so
claim-check references and serializer-specific headers survive unchanged.

### Limits and AOT

- Delivery is at-least-once. Use the inbox/outbox and idempotent handlers when redelivery is
  possible; do not claim exactly-once.
- `AckDeadlineSeconds` accepts 10 through 600 seconds. Set it longer than the normal handler
  duration.
- Pub/Sub message retention, schema support, and IAM are provider concerns and are not wrapped by
  this package.
- **Trim-clean.** `PublishTrimmed` is clean; `Google.Cloud.PubSub.V1` is not claimed as NativeAOT-certified (`scripts/aot/publish-transport-probe.ps1 -Transport GOOGLEPUBSUB`). See the [AOT transport matrix](../guides/aot.md#transport-and-store-matrix).
- `ScheduledEnqueueTimeUtc` is ignored; use the scheduling package for deferred delivery.

## Related packages

- [Jeninnet.CQRS](../packages/jeninnet-cqrs.md)
- [Jeninnet.CQRS.Transport.AzureServiceBus](../packages/jeninnet-cqrs-transport-azureservicebus.md)
- [Jeninnet.CQRS.Transport.Aws](../packages/jeninnet-cqrs-transport-aws.md)

## Links

- [Package index](../packages.md)
- [NuGet package](https://www.nuget.org/packages/Jeninnet.CQRS.Transport.GooglePubSub/)
- [Source](https://github.com/TarekNajem04/Jeninnet.CQRS/tree/main/src/Jeninnet.CQRS.Transport.GooglePubSub)
- [Package README](https://github.com/TarekNajem04/Jeninnet.CQRS/blob/main/src/Jeninnet.CQRS.Transport.GooglePubSub/README.md)
- [API reference](xref:Jeninnet.CQRS)
- [Release notes](../releases/v1.0.0-preview.2.md)
