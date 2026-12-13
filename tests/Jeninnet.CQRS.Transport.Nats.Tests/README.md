# Jeninnet.CQRS.Transport.Nats.Tests

Contract and unit tests for the NATS JetStream transport: publish/consume, durable consumers,
acknowledgement and redelivery, lifecycle and reconnect, serialization, and options validation.

```powershell
dotnet test tests/Jeninnet.CQRS.Transport.Nats.Tests/Jeninnet.CQRS.Transport.Nats.Tests.csproj -c Release
```

Integration tests use a NATS server with JetStream. Set `JENINNET_NATS_URL` or start NATS with JetStream using your usual container tooling; without it the suite reports inconclusive skips.
