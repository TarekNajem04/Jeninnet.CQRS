# Serialization

## Problem

Messages must be serialized/deserialized consistently across process boundaries and durable stores.

## Packages

- Core JSON support in runtime (default path): `AddCqrsMessageSerialization()`
- `Jeninnet.CQRS.Serialization.NewtonsoftJson`: `AddCqrsNewtonsoftJsonSerialization(...)`
- `Jeninnet.CQRS.Serialization.MessagePack`: `AddCqrsMessagePackSerialization(...)`
- Optional payload encryption: `Jeninnet.CQRS.Encryption`

## Choosing a format

`System.Text.Json` is the default in every package. The core registers `JsonMessageSerializer`
(`application/json`) through `AddCqrsMessageSerialization()`, and every transport and durable-store
registration calls it. Use it for new services and for AOT/trimming scenarios.

| Format | Registration | Content type | Role |
|---|---|---|---|
| System.Text.Json | core, `AddCqrsMessageSerialization()` (automatic) | `application/json` | Default for every transport and store |
| Newtonsoft.Json | `AddCqrsNewtonsoftJsonSerialization(...)` | `application/x-newtonsoft-json` | Optional interop with legacy or peer systems; adds a negotiated format and never replaces the default |
| MessagePack | `AddCqrsMessagePackSerialization(...)` | `application/x-msgpack` | Optional binary format |

Receive-side code selects the format from the envelope content type through
`IMessageSerializerRegistry`/`TransportMessageReader`; one serializer remains the process default.
Newtonsoft.Json is reflection-based, so keep it for interop and keep new services on
`System.Text.Json`. The schema registry describes JSON payloads only; Newtonsoft.Json and
MessagePack payloads need their own contract documentation.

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
