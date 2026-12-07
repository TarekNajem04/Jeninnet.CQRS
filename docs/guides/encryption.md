# Payload encryption

## Problem

Durable payloads and broker envelopes can contain personal data, credentials, or business data
that must not be readable from a database backup, an outbox row, or a claim-check bucket. Transport
TLS protects the wire but not the stored payload. Add authenticated encryption at the serializer
seam, with key rotation, without changing every store.

## Package

`Jeninnet.CQRS.Encryption` wraps the registered `IMessageSerializer` with AES-GCM. The encrypted
envelope records the key id, so old rows remain readable during rotation.

```powershell
dotnet add package Jeninnet.CQRS.Encryption --version 1.0.0-preview.2
```

## Setup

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

Register any custom serializer before `AddCqrsPayloadEncryption`; the encryption wrapper takes the
serializer that is currently registered as its plaintext format. The extension replaces the default
`IMessageSerializer`, so outbox, deferred, dead-letter, scheduler, and claim-check payloads use the
encrypted envelope.

## Rotation

1. Add the new key to the provider and keep the old key.
2. Change `CurrentKeyId` to the new id.
3. Deploy. New payloads use the new key; old rows still resolve their recorded key id.
4. Remove the old key only after every row written with it has been drained or replayed.

An unknown key fails with `EncryptionKeyNotFoundException`. A modified ciphertext, tag, key id, or
format header fails with `PayloadDecryptionException`; the exception never contains plaintext or key
material.

## Verification

- Round-trip a message through the encrypted serializer and confirm the plaintext does not appear
  in the envelope.
- Stage an outbox row, read it after a restart, and confirm the command is restored.
- Rotate the current key while keeping the old key and confirm an old row still decrypts.
- Remove the old key and confirm the error is clear and does not expose the plaintext.
- Tamper with the ciphertext, tag, and key id and confirm authentication fails.

## Limits

- Payload encryption is not a substitute for TLS, broker authentication, authorization, or a secret
  manager.
- Existing plaintext rows are not readable while encryption is enabled. Drain or migrate them
  before switching.
- Only the default serializer is wrapped. Additional `MessageSerializerFormat` serializers are
  separate wire formats and are not encrypted automatically.
- Key loss makes durable payloads unreadable. Back up keys and test recovery.
- AES-GCM is a platform primitive (`AesGcm.IsSupported`); the wrapper has no reflection, but the
  inner serializer must still be AOT-compatible for NativeAOT.

## Links

- [Encryption package](../packages/jeninnet-cqrs-encryption.md)
- [Serialization](serialization.md)
- [Outbox and inbox](outbox-inbox.md)
- [Claim-check package](../packages/jeninnet-cqrs-claimcheck-filesystem.md)
- [AOT and trimming](aot.md)
