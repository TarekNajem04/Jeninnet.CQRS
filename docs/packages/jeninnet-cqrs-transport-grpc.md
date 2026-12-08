# Jeninnet.CQRS.Transport.Grpc

gRPC transport for the Jeninnet CQRS pipeline.

## When to use

- Use this package for service-to-service messaging over gRPC with envelope metadata and the same
  outbox/inbox seams.
- Do not use it as a replacement for ASP.NET Core endpoint mapping or when a durable broker
  acknowledgement is required without an outbox/inbox.

## Install

```powershell
dotnet add package Jeninnet.CQRS.Transport.Grpc --version 1.0.0-preview.2
```

## Target frameworks

`net10.0;net11.0`

## Dependencies

Package references:

- `Google.Protobuf`
- `Grpc.AspNetCore`
- `Grpc.Net.Client`
- `Grpc.Tools` (build-time code generation)

## Package guide

Unary send/publish and one server-streaming subscription per handler. The canonical envelope,
headers, payload bytes, message version, and delivery mode are mapped to a generated protobuf
contract, so the serializer and CQRS pipeline stay broker-neutral.

```csharp
// Server host (authorized by default)
builder.Services.AddCqrsGrpcServer();
builder.Services.AddAuthorization();
...
app.MapCqrsGrpc();

// Client host
builder.Services.AddCqrsMessageSerialization();
builder.Services.AddSingleton<IMessageTransportHandler, OrderMessageHandler>();
builder.Services.AddCqrsGrpcClient(options => {
    options.Address = "https://orders.example.com";
    options.Subscriptions.Add(new GrpcSubscription { MessageType = typeof(OrderPlaced) });
});
```

### Topology and semantics

`MapCqrsGrpc` requires authorization by default; pass `allowAnonymous: true` only for a local,
trusted relay. Every subscriber receives every published envelope for its key, so run separate
services when tenants must not share a relay.

- `Send` is point-to-point: the server writes to one connected subscriber for the message type and
  subject. It fails with `FailedPrecondition` when no subscriber is connected.
- `Publish` fans out to every connected subscriber for the message type and subject. An empty
  subscriber set is a successful no-op; use `Send` when a consumer must be present.
- Each handler opens one server-streaming subscription per message type. The stream starts with a
  readiness acknowledgement, so `StartAsync` returns only after the server has registered it.
- The default subject comes from `TransportNamingConvention`; set `GrpcSubscription.Subject` to use
  an existing subject.
- Use the subscription subject as the tenant partition (or include the tenant in it). The relay
  routes strictly by message type and subject; the host's authorization policy must enforce the
  caller's tenant.

### Wire contract

The generated contract lives at `Protocol/cqrs_transport.proto` under
`jeninnet.cqrs.transport.v1`. It carries the message id, type, content type, payload bytes,
correlation/causation/tenant/partition metadata, timestamp, headers, message version, delivery
mode, and subject. Exchange, queue, and routing-key topology fields are rehydrated from the subject
on receive. Non-.NET clients can call `/jeninnet.cqrs.transport.v1.CqrsTransport/Send` and
`/jeninnet.cqrs.transport.v1.CqrsTransport/Subscribe` directly.

### Deadlines, cancellation, and errors

- `GrpcTransportOptions.Deadline` (default 30 seconds) applies to unary sends. `null` or
  `Timeout.InfiniteTimeSpan` disables it.
- Cancellation propagates to the gRPC call and surfaces as `OperationCanceledException`.
- A deadline or server status is mapped to `GrpcTransportException` with the `Grpc.Core.StatusCode`
  and detail preserved.
- `GrpcTransportOptions.Metadata` is sent on every call for authorization or tracing headers.
- `ConfigureChannel` customizes `GrpcChannelOptions`; use it for h2c handlers, TLS, or credentials.

### Delivery guarantee

A server-streaming message is at-most-once once written: gRPC has no broker acknowledgement in this
contract. Use the durable outbox/inbox and idempotent handlers when redelivery is required. A lost
stream reconnects and resubscribes, but an in-flight message is not replayed.

### Limits and AOT

- Targets `net10.0;net11.0` only; the ASP.NET Core gRPC server stack is not a `netstandard2.0`
  dependency.
- The transport is not a replacement for ASP.NET Core endpoint mapping; it is a messaging adapter.
- Authentication and authorization are delegated to ASP.NET Core middleware; `Metadata` carries
  credentials or tracing headers, but the server does not interpret them.
- The default gRPC message-size limit is 4 MB. Raise `GrpcServiceOptions.MaxReceiveMessageSize` and
  the channel's send/receive limits through `ConfigureChannel` for larger payloads.
- **Trim-clean.** `PublishTrimmed` is clean; the generated protobuf contract is reflection-free, but the gRPC/HTTP/2 stack is not claimed as NativeAOT-certified (`scripts/aot/publish-transport-probe.ps1 -Transport GRPC`). See the [AOT transport matrix](../guides/aot.md#transport-and-store-matrix).
- The integration suite hosts Kestrel over cleartext HTTP/2 and needs no Docker.

## Related packages

- [Jeninnet.CQRS](../packages/jeninnet-cqrs.md)
- [Jeninnet.CQRS.AspNetCore](../packages/jeninnet-cqrs-aspnetcore.md)
- [Jeninnet.CQRS.Transport.Http](../packages/jeninnet-cqrs-transport-http.md)

## Links

- [Package index](../packages.md)
- [NuGet package](https://www.nuget.org/packages/Jeninnet.CQRS.Transport.Grpc/)
- [Source](https://github.com/TarekNajem04/Jeninnet.CQRS/tree/main/src/Jeninnet.CQRS.Transport.Grpc)
- [Package README](https://github.com/TarekNajem04/Jeninnet.CQRS/blob/main/src/Jeninnet.CQRS.Transport.Grpc/README.md)
- [API reference](xref:Jeninnet.CQRS)
- [Release notes](../releases/v1.0.0-preview.2.md)
