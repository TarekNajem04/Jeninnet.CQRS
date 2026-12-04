# Jeninnet.CQRS.Serialization.Tests

`Jeninnet.CQRS.Serialization.Tests` verifies the serialization contracts and serializer
implementations used by Jeninnet.CQRS.

## Purpose

Serialization is a boundary where data can silently change shape. These tests protect message
payload compatibility, serializer selection, and the runtime's ability to round-trip messages safely
across supported serializers.

## What This Project Covers

- Serializer registry/selection behavior.
- System.Text.Json-based serialization behavior.
- Newtonsoft.Json serializer behavior (`Jeninnet.CQRS.Serialization.NewtonsoftJson`).
- MessagePack serializer behavior (`Jeninnet.CQRS.Serialization.MessagePack`).
- Round-trip and contract expectations for serialized envelopes/payloads.

## What This Project Does Not Cover

- Transport wire protocols themselves (covered by transport tests).
- Claim-check storage providers.
- Business handler behavior.

## How To Run

```powershell
dotnet test --project tests/Jeninnet.CQRS.Serialization.Tests/Jeninnet.CQRS.Serialization.Tests.csproj -c Release
```

## Relationships

- Test targets: `src/Jeninnet.CQRS.Serialization.MessagePack` and
  `src/Jeninnet.CQRS.Serialization.NewtonsoftJson`, plus core serialization contracts.
- Supports transports, deferred delivery, outbox/inbox, and any feature that persists or transmits
  messages.

## Quality Notes

- Prefer round-trip tests with explicit expected payload shapes for compatibility-sensitive cases.
- Add regression tests for every serialization bug.
- Keep versioning/format changes explicit; if a wire format changes, document and version it.
