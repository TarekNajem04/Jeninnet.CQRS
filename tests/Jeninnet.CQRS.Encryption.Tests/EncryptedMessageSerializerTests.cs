//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//
namespace Jeninnet.CQRS.Encryption.Tests;

/// <summary>Authenticated payload encryption, rotation, redaction, and durable-seam behavior.</summary>
[TestClass]
public sealed class EncryptedMessageSerializerTests {
    public TestContext? TestContext { get; set; }

    [TestMethod]
    public void RoundTrip_EncryptsPayload_AndRestoresMessage() {
        var keys = KeyRing("k1");
        var serializer = NewSerializer("k1", keys);
        var message = new SampleMessage("top-secret-value");

        var payload = serializer.Serialize(message, typeof(SampleMessage));

        MSTestAssertions.That(() => payload.Should().NotBeEmpty());
        MSTestAssertions.That(() => Encoding.ASCII.GetString(payload, 0, 4).Should().Be("JCE1"));
        MSTestAssertions.That(() => payload.AsSpan().IndexOf(Encoding.UTF8.GetBytes(message.Value)).Should().Be(-1));
        var hasKeyId = EncryptedMessageSerializer.TryGetKeyId(payload, out var keyId);
        MSTestAssertions.That(() => hasKeyId.Should().BeTrue());
        MSTestAssertions.That(() => keyId.Should().Be("k1"));

        var restored = serializer.Deserialize(payload, typeof(SampleMessage)) as SampleMessage;

        MSTestAssertions.That(() => restored.Should().Be(message));
    }

    [TestMethod]
    public void Rotation_KeepsOldPayloadReadable_AndUsesTheNewKey() {
        var oldKeys = KeyRing("old");
        var oldSerializer = NewSerializer("old", oldKeys);
        var oldPayload = oldSerializer.Serialize(new SampleMessage("before-rotation"), typeof(SampleMessage));

        var rotatedKeys = KeyRing("new", "old");
        var rotatedSerializer = NewSerializer("new", rotatedKeys);
        var restored = rotatedSerializer.Deserialize(oldPayload, typeof(SampleMessage)) as SampleMessage;
        var newPayload = rotatedSerializer.Serialize(new SampleMessage("after-rotation"), typeof(SampleMessage));

        MSTestAssertions.That(() => restored!.Value.Should().Be("before-rotation"));
        var hasKeyId = EncryptedMessageSerializer.TryGetKeyId(newPayload, out var keyId);
        MSTestAssertions.That(() => hasKeyId.Should().BeTrue());
        MSTestAssertions.That(() => keyId.Should().Be("new"));
    }

    [TestMethod]
    public void TenantQualifiedKeyId_RoundTrips() {
        const string keyId = "acme/2026-12";
        var keys = new Dictionary<string, byte[]> {
            [keyId] = RandomNumberGenerator.GetBytes(StaticEncryptionKeyProvider.KeySizeBytes),
        };
        var serializer = NewSerializer(keyId, keys);

        var payload = serializer.Serialize(new SampleMessage("tenant"), typeof(SampleMessage));
        var restored = serializer.Deserialize(payload, typeof(SampleMessage)) as SampleMessage;
        var hasKeyId = EncryptedMessageSerializer.TryGetKeyId(payload, out var readKeyId);

        MSTestAssertions.That(() => hasKeyId.Should().BeTrue());
        MSTestAssertions.That(() => readKeyId.Should().Be(keyId));
        MSTestAssertions.That(() => restored!.Value.Should().Be("tenant"));
    }

    [TestMethod]
    public void UnknownKey_ThrowsKeyNotFound_WithoutKeyMaterialOrPlaintext() {
        const string plaintext = "do-not-leak";
        var payload = NewSerializer("old", KeyRing("old"))
            .Serialize(new SampleMessage(plaintext), typeof(SampleMessage));
        var serializer = NewSerializer("new", KeyRing("new"));

        var exception = Capture<EncryptionKeyNotFoundException>(
            () => serializer.Deserialize(payload, typeof(SampleMessage)));

        MSTestAssertions.That(() => exception.KeyId.Should().Be("old"));
        MSTestAssertions.That(() => exception.Message.Should().Contain("old"));
        MSTestAssertions.That(() => exception.Message.Should().NotContain(plaintext));
        MSTestAssertions.That(() => exception.Message.Should().NotContain(KeyText("new")));
    }

    [TestMethod]
    public void TamperedCiphertext_ThrowsPayloadDecryptionException_WithoutPlaintext() {
        const string plaintext = "tamper-me";
        var payload = NewSerializer("k1", KeyRing("k1"))
            .Serialize(new SampleMessage(plaintext), typeof(SampleMessage));
        payload[^1] ^= 0x5A;

        var exception = Capture<PayloadDecryptionException>(
            () => NewSerializer("k1", KeyRing("k1")).Deserialize(payload, typeof(SampleMessage)));

        MSTestAssertions.That(() => exception.KeyId.Should().Be("k1"));
        MSTestAssertions.That(() => exception.Message.Should().NotContain(plaintext));
        MSTestAssertions.That(() => exception.InnerException.Should().BeAssignableTo<CryptographicException>());
    }

    [TestMethod]
    public void TamperedKeyId_WithAnotherKnownKey_ThrowsPayloadDecryptionException() {
        var keys = KeyRing("k1", "k2");
        var payload = NewSerializer("k1", keys)
            .Serialize(new SampleMessage("key-swap"), typeof(SampleMessage));

        // Header layout: 4 magic bytes, version, id length, then the UTF-8 id.
        payload[6] = (byte)'k';
        payload[7] = (byte)'2';

        var hasKeyId = EncryptedMessageSerializer.TryGetKeyId(payload, out var keyId);
        MSTestAssertions.That(() => hasKeyId.Should().BeTrue());
        MSTestAssertions.That(() => keyId.Should().Be("k2"));

        var exception = Capture<PayloadDecryptionException>(
            () => NewSerializer("k1", keys).Deserialize(payload, typeof(SampleMessage)));

        MSTestAssertions.That(() => exception.KeyId.Should().Be("k2"));
    }

    [TestMethod]
    public void MalformedEnvelope_ThrowsPayloadDecryptionException() {
        var exception = Capture<PayloadDecryptionException>(
            () => NewSerializer("k1", KeyRing("k1")).Deserialize([0x4A, 0x43, 0x45, 0x31], typeof(SampleMessage)));

        MSTestAssertions.That(() => exception.KeyId.Should().BeNull());
        MSTestAssertions.That(() => exception.Message.Should().Contain("invalid"));
    }

    [TestMethod]
    public void TryGetKeyId_RejectsMalformedPayloads() {
        var emptyResult = EncryptedMessageSerializer.TryGetKeyId(ReadOnlySpan<byte>.Empty, out var empty);
        var shortResult = EncryptedMessageSerializer.TryGetKeyId([1, 2, 3], out var shortKey);

        MSTestAssertions.That(() => emptyResult.Should().BeFalse());
        MSTestAssertions.That(() => empty.Should().BeNull());
        MSTestAssertions.That(() => shortResult.Should().BeFalse());
        MSTestAssertions.That(() => shortKey.Should().BeNull());
    }

    [TestMethod]
    public void StaticProvider_RejectsInvalidKeyRing() {
        var missingCurrent = Capture<ArgumentException>(() =>
            _ = new StaticEncryptionKeyProvider("missing", KeyRing("k1")));
        MSTestAssertions.That(() => missingCurrent.Message.Should().Contain("current"));

        var badSize = Capture<ArgumentException>(() =>
            _ = new StaticEncryptionKeyProvider("k1", new Dictionary<string, byte[]> { ["k1"] = new byte[31] }));
        MSTestAssertions.That(() => badSize.Message.Should().Contain("128, 192, or 256"));
    }

    [TestMethod]
    public void Registration_WrapsTheDefaultSerializer() {
        var services = new ServiceCollection();
        services.AddCqrsMessageSerialization();
        services.AddCqrsPayloadEncryption(new StaticEncryptionKeyProvider("k1", KeyRing("k1")));

        using var provider = services.BuildServiceProvider();
        var serializer = provider.GetRequiredService<IMessageSerializer>();
        var payload = serializer.Serialize(new SampleMessage("registered"), typeof(SampleMessage));
        var restored = serializer.Deserialize(payload, typeof(SampleMessage)) as SampleMessage;

        MSTestAssertions.That(() => serializer.Should().BeOfType<EncryptedMessageSerializer>());
        MSTestAssertions.That(() => serializer.ContentType.Should().Be(EncryptedMessageSerializer.ContentTypeName));
        MSTestAssertions.That(() => restored!.Value.Should().Be("registered"));
    }

    [TestMethod]
    public void Registration_RejectsDuplicateCall() {
        var services = new ServiceCollection();
        services.AddCqrsMessageSerialization();
        services.AddCqrsPayloadEncryption(new StaticEncryptionKeyProvider("k1", KeyRing("k1")));

        var exception = Capture<InvalidOperationException>(
            () => services.AddCqrsPayloadEncryption(new StaticEncryptionKeyProvider("k2", KeyRing("k2"))));

        MSTestAssertions.That(() => exception.Message.Should().Contain("once"));
    }

    [TestMethod]
    public void Registration_RequiresAKeyProvider() {
        var services = new ServiceCollection();
        services.AddCqrsMessageSerialization();
        services.AddCqrsPayloadEncryption(_ => { });

        using var provider = services.BuildServiceProvider();
        var exception = Capture<InvalidOperationException>(
            () => provider.GetRequiredService<IMessageSerializer>());

        MSTestAssertions.That(() => exception.Message.Should().Contain("KeyProvider"));
    }

    [TestMethod]
    public async Task ClaimCheck_RoundTripsEncryptedPayloadAsync() {
        var serializer = NewSerializer("k1", KeyRing("k1"));
        var store = new InMemoryClaimCheckStore();
        var payload = serializer.Serialize(new SampleMessage("claim-check"), typeof(SampleMessage));

        var key = await store.PutAsync(payload, serializer.ContentType, TestContext!.CancellationToken).ConfigureAwait(false);
        var stored = await store.GetAsync(key, TestContext.CancellationToken).ConfigureAwait(false);

        MSTestAssertions.That(() => stored.Should().NotBeNull());
        MSTestAssertions.That(() => stored!.ContentType.Should().Be(EncryptedMessageSerializer.ContentTypeName));

        var restored = serializer.Deserialize(stored!.Payload, typeof(SampleMessage)) as SampleMessage;
        MSTestAssertions.That(() => restored!.Value.Should().Be("claim-check"));
    }

    private static EncryptedMessageSerializer NewSerializer(string currentKeyId, IReadOnlyDictionary<string, byte[]> keys) {
        var inner = new JsonMessageSerializer(Options.Create(new JsonMessageSerializerOptions()));
        return new EncryptedMessageSerializer(inner, new StaticEncryptionKeyProvider(currentKeyId, keys));
    }

    private static Dictionary<string, byte[]> KeyRing(params string[] keyIds) {
        var keys = new Dictionary<string, byte[]>(StringComparer.Ordinal);
        foreach(var keyId in keyIds) {
            keys[keyId] = Encoding.UTF8.GetBytes(KeyText(keyId));
        }

        return keys;
    }

    private static string KeyText(string keyId) => keyId switch {
        "k1" => "0123456789abcdef0123456789abcdef",
        "k2" => "abcdef0123456789abcdef0123456789",
        "old" => "old-key-0123456789abcdef01234567",
        "new" => "new-key-0123456789abcdef01234567",
        _ => throw new ArgumentOutOfRangeException(nameof(keyId), keyId, "The fixture has no key text for this id."),
    };

    private static TException Capture<TException>(Action action) where TException : Exception {
        TException? captured = null;

        try {
            action();
        }
        catch(TException exception) {
            captured = exception;
        }

        MSTestAssertions.That(() => captured.Should().NotBeNull());

        return captured!;
    }

    public sealed record SampleMessage(string Value);
}
