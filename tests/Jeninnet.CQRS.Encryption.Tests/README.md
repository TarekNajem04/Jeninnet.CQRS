# Jeninnet.CQRS.Encryption.Tests

Security-focused tests for the optional AES-GCM payload envelope: round trips, key rotation,
tenant-qualified key ids, unknown keys, tampered ciphertext and key ids, malformed envelopes,
claim-check payloads, and registration guards.

```powershell
dotnet test tests/Jeninnet.CQRS.Encryption.Tests/Jeninnet.CQRS.Encryption.Tests.csproj -c Release
```

No external service is required.
