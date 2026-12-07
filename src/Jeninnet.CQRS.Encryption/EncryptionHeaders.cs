//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//
namespace Jeninnet.CQRS.Encryption;

/// <summary>
/// Optional transport header names for payload-encryption metadata. The encrypted envelope carries
/// the authoritative key id; a relay may copy this header for diagnostics or routing, but must
/// never put key material in it.
/// </summary>
public static class EncryptionHeaders {
    /// <summary>The key id header. The value is metadata, not a key.</summary>
    public const string KeyId = "x-cqrs-encryption-key-id";
}
