//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//
namespace Jeninnet.CQRS.Encryption;

/// <summary>
/// Supplies the current encryption key and the historical keys needed to read payloads written
/// before a rotation. Implementations must be thread-safe and must never log key material.
/// </summary>
/// <remarks>
/// The package deliberately does not ship a secret manager. Resolve keys from the host's secret
/// store (environment, key vault, or an in-process test fixture) and keep old keys available until
/// every durable payload written with them has been drained.
/// </remarks>
public interface IEncryptionKeyProvider {
    /// <summary>
    /// Gets the key id used for new payloads. The id is metadata, not secret material.
    /// </summary>
    string CurrentKeyId { get; }

    /// <summary>
    /// Gets the key material for <paramref name="keyId"/>.
    /// </summary>
    /// <param name="keyId">The key id read from the payload envelope.</param>
    /// <returns>The AES key material as a read-only buffer.</returns>
    /// <exception cref="EncryptionKeyNotFoundException">The key id is not configured.</exception>
    ReadOnlyMemory<byte> GetKey(string keyId);
}
