# Jeninnet.CQRS.Transport.GooglePubSub.Tests

Contract and unit tests for the Google Cloud Pub/Sub transport: publish/consume, ordering,
acknowledgement, dead-letter behavior, lifecycle, serialization, and options validation.

```powershell
dotnet test tests/Jeninnet.CQRS.Transport.GooglePubSub.Tests/Jeninnet.CQRS.Transport.GooglePubSub.Tests.csproj -c Release
```

Integration tests use the Pub/Sub emulator. Set `PUBSUB_EMULATOR_HOST` or start the emulator with your usual container tooling; without it
the suite reports inconclusive skips.
