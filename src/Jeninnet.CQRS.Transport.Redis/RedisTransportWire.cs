//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//
namespace Jeninnet.CQRS.Transport.Redis;

/// <summary>
/// Converts between the canonical <see cref="TransportEnvelope"/> and the Redis Streams field
/// layout. The payload stays opaque; metadata and caller headers use stable field names.
/// </summary>
internal static class RedisTransportWire {
    internal const string MessageIdField = "message-id";
    internal const string MessageTypeField = "message-type";
    internal const string ContentTypeField = "content-type";
    internal const string PayloadField = "payload";
    internal const string CorrelationIdField = "correlation-id";
    internal const string CausationIdField = "causation-id";
    internal const string TenantIdField = "tenant-id";
    internal const string PartitionKeyField = "partition-key";
    internal const string TimestampField = "timestamp";
    internal const string MessageVersionField = "message-version";
    internal const string DeliveryModeField = "delivery-mode";
    internal const string SubjectField = "subject";
    internal const string HeaderPrefix = "header:";

    internal const string DeadLetterHeader = "x-cqrs-dead-letter";
    internal const string DeadLetterOriginalStreamHeader = "x-cqrs-original-subject";
    internal const string DeadLetterOriginalIdHeader = "x-cqrs-original-id";
    internal const string DeadLetterReasonHeader = "x-cqrs-dead-letter-reason";
    internal const string DeliveryAttemptsHeader = "x-cqrs-delivery-attempts";

    /// <summary>Projects an envelope into Redis stream fields.</summary>
    /// <param name="envelope">The envelope to project.</param>
    /// <returns>The stream fields.</returns>
    public static NameValueEntry[] CreateFields(TransportEnvelope envelope) {
        Guard.NotNull(envelope);

        var fields = new List<NameValueEntry>(16 + envelope.Headers.Count) {
            new(MessageIdField, envelope.MessageId),
            new(MessageTypeField, envelope.MessageType),
            new(ContentTypeField, envelope.ContentType),
            new(PayloadField, envelope.Payload.ToArray()),
            new(TimestampField, envelope.Timestamp.ToString("O", CultureInfo.InvariantCulture)),
            new(MessageVersionField, envelope.MessageVersion.ToString(CultureInfo.InvariantCulture)),
            new(DeliveryModeField, envelope.DeliveryMode is TransportDeliveryMode.Send ? "send" : "publish"),
            new(SubjectField, envelope.Topology.Topic),
        };

        AddOptional(fields, CorrelationIdField, envelope.CorrelationId);
        AddOptional(fields, CausationIdField, envelope.CausationId);
        AddOptional(fields, TenantIdField, envelope.TenantId);
        AddOptional(fields, PartitionKeyField, envelope.PartitionKey);

        foreach(var header in envelope.Headers) {
            fields.Add(new NameValueEntry(HeaderPrefix + header.Key, header.Value));
        }

        return [.. fields];
    }

    /// <summary>Rebuilds the canonical envelope from a stream entry.</summary>
    /// <param name="entry">The stream entry.</param>
    /// <param name="stream">The stream the entry was read from.</param>
    /// <returns>The reconstructed envelope.</returns>
    /// <exception cref="FormatException">The entry has no message type.</exception>
    public static TransportEnvelope ReadEnvelope(StreamEntry entry, string stream) {
        Guard.NotNull(entry);
        Guard.NotNullOrWhiteSpace(stream);

        var headers = new Dictionary<string, string>(StringComparer.Ordinal);

        foreach(var field in entry.Values) {
            var name = field.Name.ToString();

            if(name.StartsWith(HeaderPrefix, StringComparison.Ordinal)) {
                headers[name.Substring(HeaderPrefix.Length)] = field.Value.ToString();
            }
        }

        var messageType = ReadString(entry, MessageTypeField) ?? TransportHeaders.GetMessageType(headers);

        if(StringCompat.IsNullOrWhiteSpace(messageType)) {
            throw new FormatException("The Redis stream entry is missing the message-type field.");
        }

        var messageVersion = ReadVersion(entry, headers);
        var contentType = ReadString(entry, ContentTypeField) ??
                          TransportHeaders.GetContentType(headers) ??
                          "application/octet-stream";

        TransportHeaders.SetMetadata(headers, messageType, messageVersion, contentType);

        var tenantId = ReadOptional(entry, TenantIdField) ??
                       ReadHeader(headers, TransportHeaders.Tenant);

        if(!StringCompat.IsNullOrWhiteSpace(tenantId)) {
            headers[TransportHeaders.Tenant] = tenantId;
        }

        var subject = ReadString(entry, SubjectField);

        if(StringCompat.IsNullOrWhiteSpace(subject)) {
            subject = stream;
        }

        var deliveryMode = string.Equals(ReadString(entry, DeliveryModeField), "send", StringComparison.OrdinalIgnoreCase)
            ? TransportDeliveryMode.Send
            : TransportDeliveryMode.Publish;
        var timestamp = DateTimeOffset.TryParse(
            ReadString(entry, TimestampField),
            CultureInfo.InvariantCulture,
            DateTimeStyles.RoundtripKind,
            out var parsedTimestamp)
            ? parsedTimestamp
            : DateTimeOffset.UtcNow;
        var payload = ReadPayload(entry);

        return new TransportEnvelope(
            ReadString(entry, MessageIdField) ??
            ReadHeader(headers, TransportEnvelopeHeaders.MessageId) ??
            Guid.NewGuid().ToString("N"),
            messageType,
            contentType,
            payload,
            ReadOptional(entry, CorrelationIdField) ?? ReadHeader(headers, TransportEnvelopeHeaders.CorrelationId),
            ReadOptional(entry, CausationIdField) ?? ReadHeader(headers, TransportEnvelopeHeaders.CausationId),
            tenantId,
            ReadOptional(entry, PartitionKeyField) ?? ReadHeader(headers, TransportEnvelopeHeaders.PartitionKey),
            timestamp,
            headers,
            new TransportTopology(subject, subject, subject, subject),
            deliveryMode) {
            MessageVersion = messageVersion,
        };
    }

    /// <summary>Creates dead-letter fields from a decoded envelope.</summary>
    /// <param name="envelope">The original envelope.</param>
    /// <param name="stream">The original stream.</param>
    /// <param name="entryId">The original stream entry id.</param>
    /// <param name="attempt">The exhausted one-based attempt.</param>
    /// <param name="error">The handler failure.</param>
    /// <returns>The dead-letter fields.</returns>
    public static NameValueEntry[] CreateDeadLetterFields(
        TransportEnvelope envelope,
        string stream,
        RedisValue entryId,
        int attempt,
        Exception error) {
        Guard.NotNull(envelope);
        Guard.NotNullOrWhiteSpace(stream);
        Guard.NotNull(error);

        var headers = envelope.Headers.ToDictionary(static pair => pair.Key, static pair => pair.Value, StringComparer.Ordinal);

        AddDeadLetterHeaders(headers, stream, entryId, attempt, error);

        return CreateFields(envelope with { Headers = headers });
    }

    /// <summary>Creates dead-letter fields from an entry that could not be decoded.</summary>
    /// <param name="entry">The malformed entry.</param>
    /// <param name="stream">The original stream.</param>
    /// <param name="attempt">The exhausted one-based attempt.</param>
    /// <param name="error">The decode failure.</param>
    /// <returns>The dead-letter fields.</returns>
    public static NameValueEntry[] CreateRawDeadLetterFields(
        StreamEntry entry,
        string stream,
        int attempt,
        Exception error) {
        Guard.NotNull(entry);
        Guard.NotNullOrWhiteSpace(stream);
        Guard.NotNull(error);

        var fields = new List<NameValueEntry>(entry.Values.Length + 5);

        foreach(var field in entry.Values) {
            var name = field.Name.ToString();

            if(!IsDeadLetterControlField(name)) {
                fields.Add(field);
            }
        }

        var headers = new Dictionary<string, string>(StringComparer.Ordinal);

        AddDeadLetterHeaders(headers, stream, entry.Id, attempt, error);

        foreach(var header in headers) {
            fields.Add(new NameValueEntry(HeaderPrefix + header.Key, header.Value));
        }

        return [.. fields];
    }

    private static void AddDeadLetterHeaders(
        Dictionary<string, string> headers,
        string stream,
        RedisValue entryId,
        int attempt,
        Exception error) {
        headers[DeadLetterHeader] = "true";
        headers[DeadLetterOriginalStreamHeader] = stream;
        headers[DeadLetterOriginalIdHeader] = entryId.ToString();
        headers[DeadLetterReasonHeader] = $"{error.GetType().Name}: {Truncate(error.Message, 1024)}";
        headers[DeliveryAttemptsHeader] = attempt.ToString(CultureInfo.InvariantCulture);
    }

    private static bool IsDeadLetterControlField(string name) {
        var candidate = name.StartsWith(HeaderPrefix, StringComparison.Ordinal)
            ? name.Substring(HeaderPrefix.Length)
            : name;

        return candidate is DeadLetterHeader or DeadLetterOriginalStreamHeader or DeadLetterOriginalIdHeader or
            DeadLetterReasonHeader or DeliveryAttemptsHeader;
    }

    private static void AddOptional(List<NameValueEntry> fields, string name, string? value) {
        if(!StringCompat.IsNullOrWhiteSpace(value)) {
            fields.Add(new NameValueEntry(name, value));
        }
    }

    private static string? ReadString(StreamEntry entry, string field) {
        var value = entry[field];

        return value.IsNull ? null : value.ToString();
    }

    private static string? ReadOptional(StreamEntry entry, string field) {
        var value = ReadString(entry, field);

        return StringCompat.IsNullOrWhiteSpace(value) ? null : value;
    }

    private static string? ReadHeader(Dictionary<string, string> headers, string name) =>
        headers.TryGetValue(name, out var value) && !StringCompat.IsNullOrWhiteSpace(value) ? value : null;

    private static int ReadVersion(StreamEntry entry, Dictionary<string, string> headers) {
        var value = ReadString(entry, MessageVersionField);

        return int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var version) && version >= 1
            ? version
            : TransportHeaders.GetMessageVersion(headers);
    }

    private static byte[] ReadPayload(StreamEntry entry) {
        var value = entry[PayloadField];

        return value.IsNull ? [] : (byte[]?)value ?? [];
    }

    private static string Truncate(string value, int length) =>
        value.Length <= length ? value : value.Substring(0, length);
}
