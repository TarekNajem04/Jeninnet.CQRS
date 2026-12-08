# Jeninnet.CQRS.Transport.SignalR

SignalR transport for the Jeninnet CQRS pipeline with automatic reconnection.

## When to use

- Use this package when messages must cross a process boundary using this transport provider.
- Do not use it for in-process-only dispatch; the core broker is enough for that. Do not mix transport concerns into domain handlers.

## Install

```powershell
dotnet add package Jeninnet.CQRS.Transport.SignalR --version 1.0.0-preview.2
```

## Target frameworks

`net10.0;net11.0`

## Dependencies

Package references:

- `Microsoft.AspNetCore.SignalR.Client`

## Package guide

SignalR transport for `Jeninnet.CQRS`: a client-side `IMessageTransport` that consumes hub
deliveries with automatic reconnection, plus a minimal relay hub for server↔client messaging.

```csharp
// Server (the hub requires an authenticated caller by default)
builder.Services.AddSignalR();
builder.Services.AddAuthorization();
app.MapCqrsSignalRHub("/cqrs");

// Client
builder.Services.AddCqrsMessageSerialization();
builder.Services.AddCqrsSignalR(options => {
 options.HubUrl = "https://orders.example.com/cqrs";
 options.ConfigureConnection = connection => {
 connection.AccessTokenProvider = () => tokenProvider.GetTokenAsync();
 };
});
```

`AddCqrsSignalR` registers the transport and a hosted
service, and wires the shared receive pipeline. User registrations made before it win (`TryAdd`).

## Delivery model

`MapCqrsSignalRHub` requires authorization by default; pass `allowAnonymous: true` only for a local,
trusted relay. Every connected client receives every published envelope, so run separate hubs/hosts
when tenants must not share a relay.

- **Publish** invokes the hub's `Publish` method; the relay hub sends the envelope only to the
 tenant/type group that matches the envelope, never to every connected client. Declare the types
 a client consumes with `SignalRTransportOptions.Subscriptions` (with an optional `TenantId`);
 the client joins those groups after connecting and re-joins them after a reconnect. A client
 with no subscriptions receives no published messages. Derive the hub and override
 `CanSubscribe` to bind a requested tenant to the caller's tenant claim. Each client transport
 dispatches to all registered handlers.
- **Send** invokes the hub's `Send` method; the relay returns the envelope to the calling
 connection, whose transport dispatches to the first handler. SignalR has no broker-side
 point-to-point queue; use hub groups or a broker when another consumer must receive it.
- Inbound envelopes are rebuilt with `TransportEnvelope` and pass through the core receive
 pipeline (filters, middleware, retry, consumption timeout).

SignalR delivery is ephemeral and at-most-once across live connections: a disconnected client
misses messages, and there is no acknowledgement or redelivery. Pair the transport with the
outbox/relay for durable handoff where the source is a local transaction.

## Reconnection

`HubConnection` is owned by the transport. Unexpected disconnects use the automatic reconnect
policy from `ReconnectDelays` (immediate, then 2, 5, 10, and 30 seconds by default); the final
delay repeats. Sends and publishes during a reconnect throw `InvalidOperationException`, so the
relay can retry instead of silently dropping the message. `ConnectionState` exposes the current
`HubConnectionState` for diagnostics.

## Scale-out and backplane

The hub and transport are stateless; any server can accept a connection. For more than one server,
configure an ASP.NET Core SignalR backplane (for example Redis) so publishes reach clients connected
to every instance. The transport does not bundle a backplane.

## Options

| Option | Default | Purpose |
|---|---|---|
| `HubUrl` | `/cqrs` | Hub URL, absolute or relative to the client base address |
| `AutomaticReconnect` | `true` | Reconnect after an unexpected disconnect |
| `ReconnectDelays` | 0, 2, 5, 10, 30 s | Delay schedule; the final entry repeats |
| `StartTimeout` | 30 s | Initial connection budget |
| `ConfigureConnection` | `null` | Customize `HttpConnectionOptions` (tokens, handlers, transports) |

The package targets `net10.0` and `net11.0` because the server-side relay hub uses the ASP.NET Core
shared framework. The client package it depends on also supports `netstandard2.0`; a standalone
client-only package can be split later if a `netstandard2.0` producer needs it.

### AOT and trimming

- **Trim-clean.** `PublishTrimmed` is clean; the SignalR client/ASP.NET Core stack is not claimed as NativeAOT-certified (`scripts/aot/publish-transport-probe.ps1 -Transport SIGNALR`). See the [AOT transport matrix](../guides/aot.md#transport-and-store-matrix).

## Related packages

- [Jeninnet.CQRS](../packages/jeninnet-cqrs.md)
- [Jeninnet.CQRS.Contracts](../packages/jeninnet-cqrs-contracts.md)
- [Jeninnet.CQRS.Diagnostics](../packages/jeninnet-cqrs-diagnostics.md)

## Architecture decisions

- [ADR-0010](../adr/ADR-0010-signalr-modern-tfms.md)

## Links

- [Package index](../packages.md)
- [NuGet package](https://www.nuget.org/packages/Jeninnet.CQRS.Transport.SignalR/)
- [Source](https://github.com/TarekNajem04/Jeninnet.CQRS/tree/main/src/Jeninnet.CQRS.Transport.SignalR)
- [Package README](https://github.com/TarekNajem04/Jeninnet.CQRS/blob/main/src/Jeninnet.CQRS.Transport.SignalR/README.md)
- [API reference](xref:Jeninnet.CQRS)
- [Release notes](../releases/v1.0.0-preview.2.md)
