//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//
namespace Jeninnet.CQRS.Encryption;

/// <summary>
/// In-memory key provider for hosts, tests, and development. Keys are copied on construction so
/// later mutation of the supplied arrays cannot change the key ring.
/// </summary>
/// <remarks>
/// This provider is a seam, not a key-management service. It keeps keys in process memory; use a
/// host-provided <see cref="IEncryptionKeyProvider"/> backed by a secret manager in production.
/// </remarks>
public sealed class StaticEncryptionKeyProvider : IEncryptionKeyProvider {
    /// <summary>The AES-256 key size in bytes. Recommended for new key rings.</summary>
    public const int KeySizeBytes = 32;

    private readonly Dictionary<string, byte[]> _keys;

    /// <summary>Initializes the key ring.</summary>
    /// <param name="currentKeyId">The key id used for new payloads; it must exist in <paramref name="keys"/>.</param>
    /// <param name="keys">The key ring, keyed by key id. AES-128, AES-192, and AES-256 key sizes are accepted.</param>
    /// <exception cref="ArgumentException">An id is empty, a key has an invalid size, or the current id is missing.</exception>
    public StaticEncryptionKeyProvider(string currentKeyId, IReadOnlyDictionary<string, byte[]> keys) {
        ArgumentException.ThrowIfNullOrWhiteSpace(currentKeyId);
        ArgumentNullException.ThrowIfNull(keys);

        _keys = new Dictionary<string, byte[]>(keys.Count, StringComparer.Ordinal);

        foreach(var pair in keys) {
            ArgumentException.ThrowIfNullOrWhiteSpace(pair.Key);

            if(pair.Value is null || pair.Value.Length is not (16 or 24 or 32)) {
                throw new ArgumentException(
                    $"Encryption key '{pair.Key}' must be 128, 192, or 256 bits.",
                    nameof(keys));
            }

            _keys[pair.Key] = [.. pair.Value];
        }

        if(!_keys.ContainsKey(currentKeyId)) {
            throw new ArgumentException(
                $"The current encryption key '{currentKeyId}' is not present in the key ring.",
                nameof(currentKeyId));
        }

        CurrentKeyId = currentKeyId;
    }

    /// <inheritdoc />
    public string CurrentKeyId { get; }

    /// <inheritdoc />
    public ReadOnlyMemory<byte> GetKey(string keyId) {
        ArgumentException.ThrowIfNullOrWhiteSpace(keyId);

        return _keys.TryGetValue(keyId, out var key)
            ? key
            : throw new EncryptionKeyNotFoundException(keyId);
    }
}
