# Jeninnet.CQRS.Transport.AzureStorageQueues.Tests

Contract and unit tests for the Azure Storage Queues transport: publish/consume, visibility and
lease behavior, poison/dead-letter handling, payload bounds, serialization, and options validation.

```powershell
dotnet test tests/Jeninnet.CQRS.Transport.AzureStorageQueues.Tests/Jeninnet.CQRS.Transport.AzureStorageQueues.Tests.csproj -c Release
```

Integration tests use Azurite. Set `CQRS_AZURITE_CONNECTION` or start Azurite with your usual container tooling; without it the suite reports inconclusive skips.
