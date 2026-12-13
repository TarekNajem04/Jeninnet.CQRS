# Jeninnet.CQRS.Transport.Redis.Tests

Contract and unit tests for the Redis Streams transport: publish/consume, consumer groups,
acknowledgement and redelivery, lifecycle and reconnect, serialization, and options validation.

```powershell
dotnet test tests/Jeninnet.CQRS.Transport.Redis.Tests/Jeninnet.CQRS.Transport.Redis.Tests.csproj -c Release
```

Integration tests use Redis. Set `JENINNET_REDIS_URL` or start Redis using your usual container tooling; without it the suite reports inconclusive skips.
