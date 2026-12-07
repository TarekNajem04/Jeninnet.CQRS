# Serialization

## Problem

Messages must be serialized/deserialized consistently across process boundaries and durable stores.

## Packages

- Core JSON support in runtime (default path)
- `Jeninnet.CQRS.Serialization.NewtonsoftJson`
- `Jeninnet.CQRS.Serialization.MessagePack`
- Optional payload encryption: `Jeninnet.CQRS.Encryption`

## Typical setup

```powershell
dotnet add package Jeninnet.CQRS.Serialization.MessagePack --version 1.0.0-preview.2
```

Register the serializer and ensure both producer and consumer agree on content type/format.

## Verification

- Round-trip a message payload.
- Verify content type negotiation.
- Verify versioning/upcasting behavior where message versions evolve.

## Limits and notes

- Wire format changes are compatibility changes; version them deliberately.
- Binary formats need explicit handling for claim-check/content type.
- AOT/trimming scenarios require compatible serializer configuration.

## Links

- [Newtonsoft.Json](../packages/jeninnet-cqrs-serialization-newtonsoftjson.md)
- [MessagePack](../packages/jeninnet-cqrs-serialization-messagepack.md)
- [Payload encryption](encryption.md)
- [Versioning](../packages/jeninnet-cqrs.md)
