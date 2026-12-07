# Jeninnet.CQRS.Sample.Migration

Compiled companion for the
[MediatR and MassTransit migration guide](../../docs/guides/migration-mediatr-masstransit.md)
and the
[NServiceBus, Rebus, and CAP migration guide](../../docs/guides/migration-nservicebus-rebus-cap.md).

It demonstrates the "after" side of both guides:

- `ICommand` / `IQuery` and their handlers with `ICqrsBroker`.
- `INotification` / `INotificationHandler` fan-out.
- Peer-style consumers (`IConsumer<T>`, `IHandleMessages<T>`, `[CapSubscribe]`) as
  `IMessageTransportHandler` plus `TransportMessageReader` and application dispatch.
- A CAP-style publisher over `IMessageTransport` with explicit envelope metadata.
- A saga state machine with correlated events, follow-up commands, a declared compensation, a
  timeout, and a terminal failure state.
- Notification outbox, deferred delivery, and in-memory transport registration.
- The in-memory test harness for handler and message assertions.

## Run

```bash
dotnet run --project samples/Jeninnet.CQRS.Sample.Migration/Jeninnet.CQRS.Sample.Migration.csproj -c Release --framework net10.0
```

The sample starts a host, runs the in-process flow, waits briefly for the outbox and saga
follow-ups, and prints the recorded messages. It exits non-zero only when a required service or
handler fails to resolve.

## Scope

This is a migration reference, not an automatic rewriter. It uses the released preview package
contracts and does not reference MediatR or MassTransit packages.
