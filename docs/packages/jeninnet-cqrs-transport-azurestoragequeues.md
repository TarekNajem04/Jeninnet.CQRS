# Jeninnet.CQRS.Transport.AzureStorageQueues

Azure Storage Queues transport for the Jeninnet CQRS pipeline.

## When to use

- Use this package for low-cost Azure queue delivery when the storage account is already part of
  the application.
- Do not use it for high-throughput or ordered broker workflows; use Azure Service Bus or another
  broker transport when those semantics are required.

## Install

```powershell
dotnet add package Jeninnet.CQRS.Transport.AzureStorageQueues --version 1.0.0-preview.2
```

## Target frameworks

`netstandard2.0;net10.0;net11.0`

## Dependencies

Package references:

- `Azure.Storage.Queues`

## Package guide

Azure Storage Queues transport for `Jeninnet.CQRS`: visibility timeout, dequeue-count poison
handling, base64 payloads, trace/tenant headers, and the shared envelope/handler contract.

```csharp
builder.Services.AddCqrsMessageSerialization();
builder.Services.AddSingleton<IMessageTransportHandler, OrderMessageHandler>();
builder.Services.AddCqrsAzureStorageQueues(options => {
    options.ConnectionString = connectionString;
    options.QueuePrefix = "orders";
});
```

`AddCqrsAzureStorageQueues` selects `CqrsTransportMode.External`, registers the transport, and adds
a hosted service that owns its lifetime. The application owns the storage account and queue
creation; `EnsureQueues` defaults to `false`.

### Queues and naming

- Each registered `IMessageTransportHandler` owns one queue. The queue name is
  `{QueuePrefix}-{handlerIndex}`, lowercased, stripped to ASCII letters/digits/hyphens, and limited
  to Azure's 63-character rule.
- `SendAsync` writes to the first handler queue; `PublishAsync` writes one message per handler.
- Set `QueuePrefix` per application. The default comes from `TransportNamingConvention.Prefix`.

### Encoding and payload limits

The transport serializes a compact JSON envelope with a base64 payload and configures
`QueueMessageEncoding.Base64`. `MaxMessageBytes` bounds the raw JSON before base64 encoding; the
default 48 KiB leaves room for base64 inside Azure's 64 KiB queue-message limit. Larger payloads are
rejected before a network call with an `ArgumentException`; use the claim-check packages for large
messages. Azure also limits queue names to 63 characters.

### Delivery model

- Receive uses `VisibilityTimeout`; the message is invisible to other consumers while the handler
  runs.
- A successful handler deletes the message. A failed handler calls `UpdateMessageAsync` with
  `RetryDelay` visibility; Azure increments `DequeueCount` on each receive.
- At `MaxDeliveryCount`, the envelope is recorded in `IDeadLetterStore` and the message is deleted.
- Delivery is at-least-once, never exactly-once. Keep handlers idempotent.
- Azure Storage Queues has no native publish/subscribe fan-out; the transport creates one queue per
  handler for publish.

### Options

| Option | Default | Purpose |
|---|---|---|
| `ConnectionString` | required | Storage connection (`UseDevelopmentStorage=true` for Azurite) |
| `QueuePrefix` | naming convention prefix | Stable per-application queue prefix |
| `EnsureQueues` | `false` | Create handler queues on startup |
| `PollInterval` | 250 ms | Idle poll interval |
| `VisibilityTimeout` | 1 minute | Receive visibility timeout |
| `RetryDelay` | 5 s | Visibility delay after failure |
| `MaxDeliveryCount` | 5 | Poison threshold |
| `MaxMessageBytes` | 48 KiB | Raw JSON limit before base64 |

### Local emulator

Azurite exposes the queue endpoint on port `10001`; the development shortcut is:

```csharp
options.ConnectionString = "UseDevelopmentStorage=true";
options.EnsureQueues = true;
```

The client pins service version `2023-11-03` because Azurite 3.38 does not accept the SDK's newest
default API version. Cloud Storage accounts continue to work with that version.

### AOT and trimming

The Azure Storage SDK is a provider dependency outside the NativeAOT claim. Verify the selected
`Azure.Storage.Queues` version before publishing natively. See the
[AOT transport matrix](../guides/aot.md).

## Related packages

- [Jeninnet.CQRS](../packages/jeninnet-cqrs.md)
- [Jeninnet.CQRS.Transport.AzureServiceBus](../packages/jeninnet-cqrs-transport-azureservicebus.md)

## Links

- [Package index](../packages.md)
- [NuGet package](https://www.nuget.org/packages/Jeninnet.CQRS.Transport.AzureStorageQueues/)
- [Transport guide](../guides/transports.md)
- [Source](https://github.com/TarekNajem04/Jeninnet.CQRS/tree/main/src/Jeninnet.CQRS.Transport.AzureStorageQueues)
- [Package README](https://github.com/TarekNajem04/Jeninnet.CQRS/blob/main/src/Jeninnet.CQRS.Transport.AzureStorageQueues/README.md)
- [API reference](xref:Jeninnet.CQRS)
- [Release notes](../releases/v1.0.0-preview.2.md)
