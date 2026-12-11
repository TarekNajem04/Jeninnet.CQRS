# Jeninnet.CQRS.Encryption

Optional AES-GCM payload encryption and key rotation for durable Jeninnet CQRS messages. The
package wraps the registered `IMessageSerializer`, so outbox, deferred, dead-letter, scheduler, and
claim-check payloads use the same encrypted envelope without changing their contracts.

## When to use

- Use this package when durable payloads or broker envelopes must be encrypted at rest or before
  they leave the application boundary.
- Do not use it as a substitute for TLS, broker authentication, authorization, or a secret manager.
- Do not enable it on an existing store without a migration plan for plaintext rows; old rows are
  not readable while the encrypted serializer is active.

## Install

```powershell
dotnet add package Jeninnet.CQRS.Encryption --version 1.0.0-preview.3
```

## Target frameworks

`net10.0;net11.0`

## Dependencies

- `Jeninnet.CQRS`
- `Jeninnet.CQRS.Contracts`

## Package guide

### Quick start

```csharp
using Jeninnet.CQRS.Encryption;
using Jeninnet.CQRS.Encryption.Extensions;
using Jeninnet.CQRS.Extensions;

var keys = new StaticEncryptionKeyProvider(
    currentKeyId: "2026-12",
    new Dictionary<string, byte[]> {
        ["2026-12"] = Convert.FromBase64String("...32-byte-key..."),
        ["2026-06"] = Convert.FromBase64String("...32-byte-key..."),
    });

builder.Services.AddCqrs();
builder.Services.AddCqrsMessageSerialization();
builder.Services.AddCqrsPayloadEncryption(keys);
```

`AddCqrsPayloadEncryption` replaces the default `IMessageSerializer` and wraps the serializer
registered before it. Register a custom serializer first if you need a different plaintext format.

### Key rotation

`IEncryptionKeyProvider.CurrentKeyId` selects the key for new payloads. The envelope records that
key id; decryption asks the provider for the same id. Keep old keys until every durable row written
with them has been drained. An unknown key throws `EncryptionKeyNotFoundException`; a tampered or
malformed payload throws `PayloadDecryptionException` with a generic message.

`EncryptedMessageSerializer.TryGetKeyId` reads the key id without decrypting the payload. The
optional `EncryptionHeaders.KeyId` transport header may carry the same metadata for relay
diagnostics; the envelope is authoritative and the header is never a secret.

### Configuration

| Option | Type | Default | Effect |
|---|---|---|---|
| `CqrsEncryptionOptions.KeyProvider` | `IEncryptionKeyProvider?` | `null` | Required key ring. No keys are built in. |

`StaticEncryptionKeyProvider` is an in-memory seam for tests and simple hosts. It accepts 128-,
192-, and 256-bit keys; 256-bit keys are recommended. Key ids are opaque strings, so a host can use
tenant-qualified ids (for example `acme/2026-12`) and resolve tenant-specific keys in its own
provider. Production hosts should implement `IEncryptionKeyProvider` over their secret manager.

### Behavior and limits

- AES-GCM is authenticated encryption. The magic, format version, and key id are authenticated as
  associated data; a changed header fails decryption.
- Encryption is opt-in. Existing plaintext rows are not readable while encryption is enabled; drain
  or migrate them before switching.
- Only the default serializer is wrapped. Additional `MessageSerializerFormat` serializers are
  separate wire formats and are not encrypted automatically.
- The wrapper uses platform AES-GCM (`AesGcm.IsSupported`) and no reflection. The inner serializer's
  AOT/trimming properties are unchanged; use a source-generated serializer for NativeAOT.
- Key loss makes durable payloads unreadable. Back up keys and test the recovery path before
  enabling encryption in production.

## Related packages

- [Jeninnet.CQRS](../packages/jeninnet-cqrs.md)
- [EF Core durable stores](../packages/jeninnet-cqrs-idempotency-entityframeworkcore.md)
- [Claim-check providers](../packages/jeninnet-cqrs-claimcheck-filesystem.md)

## Links

- [Package index](../packages.md)
- [NuGet package](https://www.nuget.org/packages/Jeninnet.CQRS.Encryption/)
- [Encryption guide](../guides/encryption.md)
- [Source](https://github.com/TarekNajem04/Jeninnet.CQRS/tree/main/src/Jeninnet.CQRS.Encryption)
- [Package README](https://github.com/TarekNajem04/Jeninnet.CQRS/blob/main/src/Jeninnet.CQRS.Encryption/README.md)
- [API reference](xref:Jeninnet.CQRS.Encryption)
- [Release notes](../releases/v1.0.0-preview.2.md)
