//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//
namespace Jeninnet.CQRS.Encryption;

/// <summary>
/// Binary envelope used by <see cref="EncryptedMessageSerializer"/>. The header is authenticated
/// as associated data, so changing the key id, format version, or magic bytes makes decryption fail.
/// </summary>
internal static class EncryptedPayloadFormat {
    internal const byte Version = 1;
    internal const int NonceSize = 12;
    internal const int TagSize = 16;
    internal const int MaxKeyIdBytes = byte.MaxValue;

    // "JCE1": Jeninnet CQRS Encryption, format version 1.
    private static readonly byte[] _magic = [0x4A, 0x43, 0x45, 0x31];

    internal static byte[] BuildHeader(string keyId) {
        ArgumentException.ThrowIfNullOrWhiteSpace(keyId);

        var idBytes = Encoding.UTF8.GetBytes(keyId);
        if(idBytes.Length is 0 or > MaxKeyIdBytes) {
            throw new ArgumentException(
                $"The encryption key id must be between 1 and {MaxKeyIdBytes} UTF-8 bytes.",
                nameof(keyId));
        }

        var header = new byte[_magic.Length + 2 + idBytes.Length];
        _magic.CopyTo(header, 0);
        header[_magic.Length] = Version;
        header[_magic.Length + 1] = (byte)idBytes.Length;
        idBytes.CopyTo(header, _magic.Length + 2);

        return header;
    }

    internal static byte[] WriteEnvelope(
        ReadOnlySpan<byte> header,
        ReadOnlySpan<byte> nonce,
        ReadOnlySpan<byte> tag,
        ReadOnlySpan<byte> ciphertext) {
        var envelope = new byte[header.Length + nonce.Length + tag.Length + ciphertext.Length];
        header.CopyTo(envelope);
        nonce.CopyTo(envelope.AsSpan(header.Length));
        tag.CopyTo(envelope.AsSpan(header.Length + nonce.Length));
        ciphertext.CopyTo(envelope.AsSpan(header.Length + nonce.Length + tag.Length));

        return envelope;
    }

    internal static bool TryReadHeader(ReadOnlySpan<byte> payload, out EncryptedPayloadHeader header) {
        header = default;

        if(payload.Length < _magic.Length + 2) {
            return false;
        }

        if(!payload[.._magic.Length].SequenceEqual(_magic) || payload[_magic.Length] != Version) {
            return false;
        }

        var keyIdLength = payload[_magic.Length + 1];
        var headerLength = _magic.Length + 2 + keyIdLength;

        if(keyIdLength == 0 || payload.Length < headerLength + NonceSize + TagSize) {
            return false;
        }

        var keyId = Encoding.UTF8.GetString(payload.Slice(_magic.Length + 2, keyIdLength));
        if(string.IsNullOrWhiteSpace(keyId)) {
            return false;
        }

        header = new EncryptedPayloadHeader(keyId, headerLength);

        return true;
    }

    internal static bool TryReadKeyId(ReadOnlySpan<byte> payload, [NotNullWhen(true)] out string? keyId) {
        if(TryReadHeader(payload, out var header)) {
            keyId = header.KeyId;

            return true;
        }

        keyId = null;

        return false;
    }
}

/// <summary>Parsed encryption header offsets.</summary>
internal readonly struct EncryptedPayloadHeader(string keyId, int headerLength) {
    internal string KeyId { get; } = keyId;

    internal int HeaderLength { get; } = headerLength;

    internal int NonceOffset => HeaderLength;

    internal int TagOffset => HeaderLength + EncryptedPayloadFormat.NonceSize;

    internal int CiphertextOffset => TagOffset + EncryptedPayloadFormat.TagSize;
}
