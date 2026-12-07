//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//
namespace Jeninnet.CQRS.Encryption;

/// <summary>
/// Raised when a payload references an encryption key that the current provider does not know.
/// The key id is metadata; the exception never contains key material or plaintext.
/// </summary>
// RCS1194 (full BCL constructor set) is deliberately not applied: the key id is
// fundamental to the failure and a parameterless/message-only constructor could not
// establish it. Serialization constructors are omitted per SYSLIB0051.
#pragma warning disable RCS1194 // Justification: key id is fundamental; serialization ctor omitted per SYSLIB0051.
public sealed class EncryptionKeyNotFoundException : Exception {
    /// <summary>Initializes the exception for <paramref name="keyId"/>.</summary>
    /// <param name="keyId">The unknown key id.</param>
    public EncryptionKeyNotFoundException(string keyId)
        : base($"Encryption key '{keyId}' is not configured.") {
        ArgumentException.ThrowIfNullOrWhiteSpace(keyId);
        KeyId = keyId;
    }

    /// <summary>Gets the key id that was not configured.</summary>
    public string KeyId { get; }
}
#pragma warning restore RCS1194
