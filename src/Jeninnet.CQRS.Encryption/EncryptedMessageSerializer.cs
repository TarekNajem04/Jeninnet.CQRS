//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//
namespace Jeninnet.CQRS.Encryption;

/// <summary>
/// Wraps another <see cref="IMessageSerializer"/> with AES-GCM authenticated encryption. The
/// envelope carries the key id used to encrypt it, so a rotated key ring can read older rows while
/// new rows use the current key.
/// </summary>
/// <remarks>
/// The wrapper encrypts the default serializer's output. It is opt-in: without
/// <c>AddCqrsPayloadEncryption</c>, stored payloads keep their previous format. AES-GCM protects
/// payloads at rest and in durable stores; it is not a replacement for TLS, broker security, or a
/// secret manager.
/// </remarks>
public sealed class EncryptedMessageSerializer : IMessageSerializer {
    /// <summary>The content type recorded for encrypted payloads.</summary>
    public const string ContentTypeName = "application/vnd.jeninnet.cqrs.encrypted";

    private readonly IMessageSerializer _inner;
    private readonly IEncryptionKeyProvider _keys;

    /// <summary>Initializes the serializer.</summary>
    /// <param name="inner">The serializer that produces and reads the plaintext payload.</param>
    /// <param name="keys">The key provider used for new payloads and historical decryption.</param>
    /// <exception cref="PlatformNotSupportedException">AES-GCM is not supported on this platform.</exception>
    public EncryptedMessageSerializer(IMessageSerializer inner, IEncryptionKeyProvider keys) {
        _inner = inner ?? throw new ArgumentNullException(nameof(inner));
        _keys = keys ?? throw new ArgumentNullException(nameof(keys));

        if(!AesGcm.IsSupported) {
            throw new PlatformNotSupportedException(
                "AES-GCM is not supported by the current platform. Payload encryption cannot be enabled.");
        }
    }

    /// <inheritdoc />
    public string ContentType => ContentTypeName;

    /// <inheritdoc />
    public byte[] Serialize(object message, Type messageType) {
        ArgumentNullException.ThrowIfNull(messageType);

        var plaintext = _inner.Serialize(message, messageType);
        var keyId = _keys.CurrentKeyId;
        var key = GetKey(keyId);
        var header = EncryptedPayloadFormat.BuildHeader(keyId);
        var nonce = RandomNumberGenerator.GetBytes(EncryptedPayloadFormat.NonceSize);
        var tag = new byte[EncryptedPayloadFormat.TagSize];
        var ciphertext = new byte[plaintext.Length];

        using(var aes = new AesGcm(key.Span, EncryptedPayloadFormat.TagSize)) {
            aes.Encrypt(nonce, plaintext, ciphertext, tag, header);
        }

        return EncryptedPayloadFormat.WriteEnvelope(header, nonce, tag, ciphertext);
    }

    /// <inheritdoc />
    public object? Deserialize(ReadOnlySpan<byte> payload, Type messageType) {
        ArgumentNullException.ThrowIfNull(messageType);

        if(!EncryptedPayloadFormat.TryReadHeader(payload, out var header)) {
            throw new PayloadDecryptionException(
                "The encrypted payload has an invalid or truncated envelope.");
        }

        var key = GetKey(header.KeyId);
        var nonce = payload.Slice(header.NonceOffset, EncryptedPayloadFormat.NonceSize);
        var tag = payload.Slice(header.TagOffset, EncryptedPayloadFormat.TagSize);
        var ciphertext = payload.Slice(header.CiphertextOffset);
        var plaintext = new byte[ciphertext.Length];

        try {
            using var aes = new AesGcm(key.Span, EncryptedPayloadFormat.TagSize);
            aes.Decrypt(nonce, ciphertext, tag, plaintext, payload[..header.HeaderLength]);
        }
        catch(CryptographicException exception) {
            throw new PayloadDecryptionException(
                $"The encrypted payload for key '{header.KeyId}' could not be authenticated.",
                header.KeyId,
                exception);
        }

        return _inner.Deserialize(plaintext, messageType);
    }

    /// <summary>
    /// Reads the key id from an encrypted envelope without decrypting it. The key id is metadata
    /// and is authenticated when the payload is decrypted.
    /// </summary>
    /// <param name="payload">The encrypted payload.</param>
    /// <param name="keyId">The key id when the envelope header is valid.</param>
    /// <returns><see langword="true"/> when the envelope header is valid.</returns>
    public static bool TryGetKeyId(ReadOnlySpan<byte> payload, [NotNullWhen(true)] out string? keyId) =>
        EncryptedPayloadFormat.TryReadKeyId(payload, out keyId);

    private ReadOnlyMemory<byte> GetKey(string keyId) {
        var key = _keys.GetKey(keyId);

        if(key.Length is not (16 or 24 or 32)) {
            throw new InvalidOperationException(
                $"The encryption key provider returned a {key.Length * 8}-bit key. Use 128, 192, or 256 bits.");
        }

        return key;
    }
}
