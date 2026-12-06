# Jeninnet.CQRS.Sample.Migration

Compiled companion for the
[MediatR and MassTransit migration guide](../../docs/guides/migration-mediatr-masstransit.md).

It demonstrates the "after" side of the guide:

- `ICommand` / `IQuery` and their handlers with `ICqrsBroker`.
- `INotification` / `INotificationHandler` fan-out.
- A MassTransit-style consumer as `IMessageTransportHandler` plus
  `TransportMessageReader` and application dispatch.
- A saga state machine with correlated events and follow-up commands.
- Notification outbox registration.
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
