# Jeninnet.CQRS.ClaimCheck.Tests

`Jeninnet.CQRS.ClaimCheck.Tests` verifies concrete claim-check store implementations. It combines
shared contract coverage with provider-specific scenarios.

## Purpose

The claim-check pattern moves large payloads out of the message transport and leaves a small
reference behind. This project ensures store implementations keep that promise reliably: payloads
can be stored, retrieved, and cleaned up according to the expected contract.

## What This Project Covers

- File-system claim-check store behavior.
- Amazon S3 claim-check behavior (when the configured environment is available).
- Shared contract behavior from `Jeninnet.CQRS.ClaimCheck.Contracts`.
- Provider-specific edge cases such as content handling, missing payloads, and storage-specific
  failure conditions.

## What This Project Does Not Cover

- Transport-level claim-check integration for a specific broker (covered by transport tests).
- EF Core durable store internals (covered by EF Core test projects).
- The core claim-check abstraction design itself.

## How To Run

```powershell
dotnet test --project tests/Jeninnet.CQRS.ClaimCheck.Tests/Jeninnet.CQRS.ClaimCheck.Tests.csproj -c Release
```

Some scenarios may require external services or Docker-backed dependencies. When a required
environment is unavailable, the affected test should report as inconclusive rather than producing a
false failure.

## Relationships

- Test targets: `Jeninnet.CQRS.ClaimCheck.FileSystem`, `Jeninnet.CQRS.ClaimCheck.AmazonS3`, and
  related claim-check abstractions.
- Reuses shared contracts from `tests/Jeninnet.CQRS.ClaimCheck.Contracts`.
- Supports transport and durable-store features that depend on claim-check storage.

## Quality Notes

- Keep provider-specific tests separate from shared contract assertions.
- Use unique keys/prefixes and clean up test data.
- Prefer real storage behavior over mocks when validating provider adapters.
