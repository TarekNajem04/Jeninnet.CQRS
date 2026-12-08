//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//
namespace Jeninnet.CQRS.Transport.Http;

/// <summary>
/// Converts between the canonical <see cref="TransportEnvelope"/> and the HTTP wire format.
/// Receivers can use <see cref="ReadEnvelope"/> instead of reimplementing the header contract.
/// </summary>
public static class HttpTransportWire {
    /// <summary>
    /// Builds the HTTP header set for an envelope. Well-known metadata keeps its canonical header
    /// name; caller-supplied headers are prefixed with <see cref="HttpTransportHeaders.HeaderPrefix"/>.
    /// </summary>
    /// <param name="envelope">The envelope to project.</param>
    /// <returns>A case-insensitive header map.</returns>
    public static IReadOnlyDictionary<string, string> CreateHeaders(TransportEnvelope envelope) {
        Guard.NotNull(envelope);

        var headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) {
            [HttpTransportHeaders.MessageId] = envelope.MessageId,
            [HttpTransportHeaders.DeliveryMode] = envelope.DeliveryMode is TransportDeliveryMode.Send ? "send" : "publish",
            [HttpTransportHeaders.Timestamp] = envelope.Timestamp.ToString("O", System.Globalization.CultureInfo.InvariantCulture),
            [HttpTransportHeaders.Exchange] = envelope.Topology.Exchange,
            [HttpTransportHeaders.Queue] = envelope.Topology.Queue,
            [HttpTransportHeaders.Topic] = envelope.Topology.Topic,
            [HttpTransportHeaders.RoutingKey] = envelope.Topology.RoutingKey,
        };

        TransportHeaders.SetMetadata(headers, envelope.MessageType, envelope.MessageVersion, envelope.ContentType);

        if(!StringCompat.IsNullOrWhiteSpace(envelope.CorrelationId)) {
            headers[HttpTransportHeaders.CorrelationId] = envelope.CorrelationId;
        }

        if(!StringCompat.IsNullOrWhiteSpace(envelope.CausationId)) {
            headers[HttpTransportHeaders.CausationId] = envelope.CausationId;
        }

        if(!StringCompat.IsNullOrWhiteSpace(envelope.TenantId)) {
            headers[HttpTransportHeaders.PartitionKey] = envelope.PartitionKey ?? string.Empty;
            headers[TransportHeaders.Tenant] = envelope.TenantId;
        } else if(!StringCompat.IsNullOrWhiteSpace(envelope.PartitionKey)) {
            headers[HttpTransportHeaders.PartitionKey] = envelope.PartitionKey;
        }

        foreach(var pair in envelope.Headers) {
            var name = TransportTraceContext.CanonicalHeaderName(pair.Key)
                ?? (HttpTransportHeaders.HeaderPrefix + pair.Key);
            headers[name] = pair.Value;
        }

        return headers;
    }

    /// <summary>
    /// Reconstructs the canonical envelope from HTTP headers and a payload body.
    /// </summary>
    /// <param name="headers">The request headers, including content headers.</param>
    /// <param name="payload">The request body bytes.</param>
    /// <param name="namingConvention">
    /// Optional fallback used when the sender omitted topology headers. When omitted, the sender's
    /// topology is used as-is.
    /// </param>
    /// <returns>The reconstructed envelope.</returns>
    /// <exception cref="FormatException">The message type header is missing or empty.</exception>
    public static TransportEnvelope ReadEnvelope(
        IReadOnlyDictionary<string, string> headers,
        byte[] payload,
        TransportNamingConvention? namingConvention = null) {
        Guard.NotNull(headers);
        Guard.NotNull(payload);

        var normalized = new Dictionary<string, string>(headers.Count, StringComparer.OrdinalIgnoreCase);

        foreach(var pair in headers) {
            normalized[pair.Key] = pair.Value;
        }

        var messageType = TransportHeaders.GetMessageType(normalized);

        if(StringCompat.IsNullOrWhiteSpace(messageType)) {
            throw new FormatException("The HTTP request is missing the message-type header.");
        }

        var messageVersion = TransportHeaders.GetMessageVersion(normalized);
        var contentType = TransportHeaders.GetContentType(normalized) ?? "application/octet-stream";
        var envelopeHeaders = new Dictionary<string, string>(StringComparer.Ordinal);

        foreach(var pair in normalized) { // NOSONAR: Explicit loop is clearer and faster than a LINQ pipeline here.
            if(pair.Key.StartsWith(HttpTransportHeaders.HeaderPrefix, StringComparison.OrdinalIgnoreCase)) {
                envelopeHeaders[pair.Key.Substring(HttpTransportHeaders.HeaderPrefix.Length)] = pair.Value;
            } else if(TransportTraceContext.CanonicalHeaderName(pair.Key) is { } traceName) {
                // W3C trace headers stay unprefixed so a proxy or another service can correlate.
                envelopeHeaders[traceName] = pair.Value;
            }
        }

        TransportHeaders.SetMetadata(envelopeHeaders, messageType, messageVersion, contentType);

        var tenantId = normalized.TryGetValue(TransportHeaders.Tenant, out var tenant) && !StringCompat.IsNullOrWhiteSpace(tenant)
            ? tenant
            : null;

        if(tenantId is not null) {
            envelopeHeaders[TransportHeaders.Tenant] = tenantId;
        }

        var topology = ReadTopology(normalized, messageType, namingConvention);
        var timestamp = normalized.TryGetValue(HttpTransportHeaders.Timestamp, out var timestampText) &&
                        DateTimeOffset.TryParse(timestampText, System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.RoundtripKind, out var parsed)
            ? parsed
            : DateTimeOffset.UtcNow;
        var deliveryMode = normalized.TryGetValue(HttpTransportHeaders.DeliveryMode, out var mode) &&
                           string.Equals(mode, "send", StringComparison.OrdinalIgnoreCase)
            ? TransportDeliveryMode.Send
            : TransportDeliveryMode.Publish;

        return new TransportEnvelope(
            normalized.TryGetValue(HttpTransportHeaders.MessageId, out var messageId) && !StringCompat.IsNullOrWhiteSpace(messageId)
                ? messageId
                : Guid.NewGuid().ToString("N"),
            messageType,
            contentType,
            payload,
            ReadOptional(normalized, HttpTransportHeaders.CorrelationId),
            ReadOptional(normalized, HttpTransportHeaders.CausationId),
            tenantId,
            ReadOptional(normalized, HttpTransportHeaders.PartitionKey),
            timestamp,
            envelopeHeaders,
            topology,
            deliveryMode) {
            MessageVersion = messageVersion,
        };
    }

    /// <summary>The default allowed difference between the signed timestamp and the receiver clock.</summary>
    public static readonly TimeSpan DefaultMaxClockSkew = TimeSpan.FromMinutes(5);

    /// <summary>
    /// Verifies the HMAC-SHA256 signature of a received message. The signature covers the message id,
    /// type, tenant, timestamp, and a SHA-256 hash of the body, so metadata cannot be altered or
    /// replayed outside the allowed clock skew.
    /// </summary>
    /// <param name="headers">The request headers.</param>
    /// <param name="payload">The raw request body.</param>
    /// <param name="secret">The shared secret.</param>
    /// <param name="headerName">The signature header name; defaults to <see cref="HttpTransportHeaders.Signature"/>.</param>
    /// <param name="maxClockSkew">The allowed timestamp difference; defaults to <see cref="DefaultMaxClockSkew"/>.</param>
    /// <param name="clock">The clock used for the skew check; defaults to <see cref="TimeProvider.System"/>.</param>
    /// <returns><see langword="true"/> when the message is authentic, unmodified, and fresh.</returns>
    public static bool VerifySignature(
        IReadOnlyDictionary<string, string> headers,
        byte[] payload,
        string secret,
        string headerName = HttpTransportHeaders.Signature,
        TimeSpan? maxClockSkew = null,
        TimeProvider? clock = null) {
        Guard.NotNull(headers);
        Guard.NotNull(payload);
        Guard.NotNullOrWhiteSpace(secret);
        Guard.NotNullOrWhiteSpace(headerName);

        var skew = maxClockSkew ?? DefaultMaxClockSkew;
        if(skew < TimeSpan.Zero) {
            throw new ArgumentOutOfRangeException(nameof(maxClockSkew), skew, "The allowed clock skew must not be negative.");
        }

        if(!TryRead(headers, headerName, out var provided) || StringCompat.IsNullOrWhiteSpace(provided)) {
            return false;
        }

        // A missing or malformed timestamp is a failed verification, never a pass.
        if(!TryRead(headers, HttpTransportHeaders.Timestamp, out var timestampText) ||
           !DateTimeOffset.TryParse(
               timestampText,
               System.Globalization.CultureInfo.InvariantCulture,
               System.Globalization.DateTimeStyles.RoundtripKind,
               out var timestamp)) {
            return false;
        }

        var now = (clock ?? TimeProvider.System).GetUtcNow();
        if((now - timestamp).Duration() > skew) {
            return false;
        }

        var expected = ComputeSignature(headers, payload, secret);

        return FixedTimeEquals(provided, expected);
    }

    /// <summary>
    /// Computes the HMAC-SHA256 signature for an envelope's headers and body. Call it after all
    /// metadata headers are set and before adding the signature header itself.
    /// </summary>
    /// <param name="headers">The metadata headers.</param>
    /// <param name="payload">The serialized body.</param>
    /// <param name="secret">The shared secret.</param>
    /// <returns>A <c>sha256=&lt;hex&gt;</c> signature.</returns>
    public static string ComputeSignature(
        IReadOnlyDictionary<string, string> headers,
        byte[] payload,
        string secret) {
        Guard.NotNull(headers);
        Guard.NotNull(payload);
        Guard.NotNullOrWhiteSpace(secret);

        var canonical = BuildCanonicalMessage(headers, payload);
        using var hmac = new System.Security.Cryptography.HMACSHA256(Encoding.UTF8.GetBytes(secret));
        var hash = hmac.ComputeHash(Encoding.UTF8.GetBytes(canonical));

        return "sha256=" + ToHex(hash);
    }

    /// <summary>
    /// Builds the canonical string that the signature covers. The version prefix keeps the scheme
    /// evolvable without silently accepting a weaker signature.
    /// </summary>
    private static string BuildCanonicalMessage(IReadOnlyDictionary<string, string> headers, byte[] payload) {
        var payloadHash = ComputePayloadHash(payload);

        return string.Join(
            "\n",
            "v1",
            ReadHeader(headers, HttpTransportHeaders.MessageId),
            ReadHeader(headers, TransportHeaders.MessageType) ?? ReadHeader(headers, TransportHeaders.LegacyMessageType),
            ReadHeader(headers, TransportHeaders.Tenant),
            ReadHeader(headers, HttpTransportHeaders.Timestamp),
            payloadHash);
    }

    private static string ReadHeader(IReadOnlyDictionary<string, string> headers, string name) =>
        TryRead(headers, name, out var value) ? value ?? string.Empty : string.Empty;

    private static string ComputePayloadHash(byte[] payload) {
#if NETSTANDARD2_0
        using var sha = System.Security.Cryptography.SHA256.Create();
        return ToHex(sha.ComputeHash(payload));
#else
        return ToHex(System.Security.Cryptography.SHA256.HashData(payload));
#endif
    }

    private static string ToHex(byte[] bytes) {
#if NETSTANDARD2_0
        return BitConverter.ToString(bytes).Replace("-", string.Empty).ToLowerInvariant();
#else
        return Convert.ToHexStringLower(bytes);
#endif
    }

    private static bool FixedTimeEquals(string left, string right) {
        // Compare the decoded signature bytes in constant time; the length is not secret.
        var leftBytes = ParseSignatureHex(left);
        var rightBytes = ParseSignatureHex(right);

        if(leftBytes is null || rightBytes is null || leftBytes.Length != rightBytes.Length) {
            return false;
        }

        var difference = 0;

        for(var index = 0; index < leftBytes.Length; index++) {
            difference |= leftBytes[index] ^ rightBytes[index];
        }

        return difference is 0;
    }

    private static byte[]? ParseSignatureHex(string value) {
        var hex = value.StartsWith("sha256=", StringComparison.OrdinalIgnoreCase)
            ? value.Substring("sha256=".Length)
            : value;

        if(hex.Length == 0 || hex.Length % 2 != 0) {
            return null;
        }

        var bytes = new byte[hex.Length / 2];

        for(var index = 0; index < bytes.Length; index++) {
#if NETSTANDARD2_0
            var pair = hex.Substring(index * 2, 2);
#else
            var pair = hex.AsSpan(index * 2, 2);
#endif

            if(!byte.TryParse(
                   pair,
                   System.Globalization.NumberStyles.HexNumber,
                   System.Globalization.CultureInfo.InvariantCulture,
                   out bytes[index])) {
                return null;
            }
        }

        return bytes;
    }

    private static string? ReadOptional(IReadOnlyDictionary<string, string> headers, string name) =>
        headers.TryGetValue(name, out var value) && !StringCompat.IsNullOrWhiteSpace(value) ? value : null;

    private static bool TryRead(IReadOnlyDictionary<string, string> headers, string name, out string? value) {
        foreach(var pair in headers) { // NOSONAR: Explicit loop is clearer and faster than a LINQ pipeline here.
            if(string.Equals(pair.Key, name, StringComparison.OrdinalIgnoreCase)) {
                value = pair.Value;

                return true;
            }
        }

        value = null;

        return false;
    }

    private static TransportTopology ReadTopology(
        IReadOnlyDictionary<string, string> headers,
        string messageType,
        TransportNamingConvention? namingConvention) {
        var exchange = ReadOptional(headers, HttpTransportHeaders.Exchange);
        var queue = ReadOptional(headers, HttpTransportHeaders.Queue);
        var topic = ReadOptional(headers, HttpTransportHeaders.Topic);
        var routingKey = ReadOptional(headers, HttpTransportHeaders.RoutingKey);

        if(exchange is not null && queue is not null && topic is not null && routingKey is not null) {
            return new TransportTopology(exchange, queue, topic, routingKey);
        }

        var resolvedType = Type.GetType(messageType, throwOnError: false);

        if(resolvedType is not null && namingConvention is not null) {
            return namingConvention.Describe(resolvedType);
        }

        return new TransportTopology(exchange ?? string.Empty, queue ?? string.Empty, topic ?? string.Empty, routingKey ?? string.Empty);
    }
}
