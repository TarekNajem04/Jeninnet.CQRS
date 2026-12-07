# Jeninnet.CQRS.Encryption

Optional AES-GCM payload encryption and key rotation for durable Jeninnet CQRS messages. The
package wraps the registered `IMessageSerializer`, so outbox, deferred, dead-letter, scheduler, and
claim-check payloads use the same encrypted envelope without changing their contracts.

## Install

```powershell
dotnet add package Jeninnet.CQRS.Encryption --version 1.0.0-preview.2
```

## Quick start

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

`AddCqrsPayloadEncryption` replaces the default `IMessageSerializer` with
`EncryptedMessageSerializer` and wraps the serializer that was registered before it. Register a
custom serializer first if you need a different plaintext format.

## Key rotation

`IEncryptionKeyProvider.CurrentKeyId` selects the key for new payloads. The encrypted envelope
records that key id; decryption asks the provider for the same id. Keep old keys in the provider
until every durable row written with them has been drained. An unknown key throws
`EncryptionKeyNotFoundException` with the key id only. A tampered or malformed payload throws
`PayloadDecryptionException`; the message never contains plaintext or key material.

`EncryptedMessageSerializer.TryGetKeyId` reads the key id from an envelope without decrypting it.
The optional `EncryptionHeaders.KeyId` transport header may carry the same metadata for relay
diagnostics; the envelope remains authoritative and the header is never a secret.

## Configuration

| Option | Type | Default | Effect |
|---|---|---|---|
| `CqrsEncryptionOptions.KeyProvider` | `IEncryptionKeyProvider?` | `null` | Required key ring. No keys are built in. |

`StaticEncryptionKeyProvider` is an in-memory seam for tests and simple hosts. It accepts 128-, 192-,
and 256-bit keys; 256-bit keys are recommended. Key ids are opaque strings, so a host can use
tenant-qualified ids (for example `acme/2026-12`) and resolve tenant-specific keys in its own
provider. Production hosts should implement `IEncryptionKeyProvider` over their secret manager and
must not log key material.

## Behavior and limits

- AES-GCM is authenticated encryption. The envelope header (magic, version, key id) is authenticated
  as associated data, so a changed key id or version fails decryption.
- The package protects payloads at rest and in durable stores. It is **not** a substitute for TLS,
  broker authentication, or a secret manager.
- Encryption is opt-in. Existing plaintext rows are not readable while encryption is enabled; drain
  or migrate them before switching the serializer. There is no automatic re-encryption.
- Only the default serializer is wrapped. Additional `MessageSerializerFormat` serializers are
  separate wire formats and are not encrypted automatically; use the encrypted default when
  encryption is required.
- The wrapper uses platform AES-GCM (`AesGcm.IsSupported`) and no reflection. The inner serializer's
  AOT/trimming properties are unchanged; use a source-generated serializer for NativeAOT.
- Key loss makes durable payloads unreadable. Back up keys and test the recovery path before
  enabling encryption in production.

## Links

- [Documentation](https://tareknajem04.github.io/Jeninnet.CQRS/packages/jeninnet-cqrs-encryption.html)
- [Encryption guide](https://tareknajem04.github.io/Jeninnet.CQRS/guides/encryption.html)
- [API reference](https://tareknajem04.github.io/Jeninnet.CQRS/api/Jeninnet.CQRS.Encryption.html)
- [NuGet package](https://www.nuget.org/packages/Jeninnet.CQRS.Encryption/)
