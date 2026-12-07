//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//
namespace Jeninnet.CQRS.Encryption;

/// <summary>
/// Raised when an encrypted payload is malformed, was tampered with, or cannot be authenticated.
/// The message contains only the key id and a generic failure reason; it never contains plaintext
/// or key material.
/// </summary>
// RCS1194 (full BCL constructor set) is deliberately not applied: the key id and generic
// failure description are the stable contract. Serialization constructors are omitted per
// SYSLIB0051.
#pragma warning disable RCS1194 // Justification: key id is metadata; serialization ctor omitted per SYSLIB0051.
public sealed class PayloadDecryptionException : Exception {
    /// <summary>Initializes the exception.</summary>
    /// <param name="message">The generic failure description.</param>
    /// <param name="keyId">The key id when the envelope was readable; otherwise <see langword="null"/>.</param>
    /// <param name="innerException">The optional cryptographic cause.</param>
    public PayloadDecryptionException(string message, string? keyId = null, Exception? innerException = null)
        : base(message, innerException) {
        ArgumentException.ThrowIfNullOrWhiteSpace(message);
        KeyId = keyId;
    }

    /// <summary>Gets the key id when the envelope header was readable.</summary>
    public string? KeyId { get; }
}
#pragma warning restore RCS1194
