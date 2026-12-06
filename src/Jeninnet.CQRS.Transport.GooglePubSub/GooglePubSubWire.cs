//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//
namespace Jeninnet.CQRS.Transport.GooglePubSub;

/// <summary>Maps the canonical envelope to and from Pub/Sub messages.</summary>
internal static class GooglePubSubWire {
    /// <summary>Creates a Pub/Sub message for an outgoing envelope.</summary>
    /// <param name="envelope">The envelope to project.</param>
    /// <param name="enableOrdering">Whether to set the partition key as the ordering key.</param>
    /// <returns>The Pub/Sub message.</returns>
    public static PubsubMessage CreateMessage(TransportEnvelope envelope, bool enableOrdering) {
        Guard.NotNull(envelope);

        var message = new PubsubMessage {
            Data = ByteString.CopyFrom(envelope.Payload.ToArray()),
        };

        if(enableOrdering && !StringCompat.IsNullOrWhiteSpace(envelope.PartitionKey)) {
            message.OrderingKey = envelope.PartitionKey;
        }

        foreach(var header in envelope.Headers) {
            message.Attributes[header.Key] = header.Value;
        }

        return message;
    }

    /// <summary>Rebuilds the canonical envelope from a Pub/Sub message.</summary>
    /// <param name="message">The received message.</param>
    /// <param name="topic">The topic id that produced the message.</param>
    /// <param name="deliveryAttempt">The Pub/Sub delivery attempt, when available.</param>
    /// <returns>The reconstructed envelope.</returns>
    /// <exception cref="FormatException">The message has no message-type attribute.</exception>
    public static TransportEnvelope ReadEnvelope(PubsubMessage message, string topic, int deliveryAttempt) {
        Guard.NotNull(message);
        Guard.NotNullOrWhiteSpace(topic);

        var headers = new Dictionary<string, string>(StringComparer.Ordinal);

        foreach(var attribute in message.Attributes) {
            headers[attribute.Key] = attribute.Value;
        }

        var messageType = TransportHeaders.GetMessageType(headers);

        if(StringCompat.IsNullOrWhiteSpace(messageType)) {
            throw new FormatException("The Pub/Sub message is missing the message-type attribute.");
        }

        var messageVersion = TransportHeaders.GetMessageVersion(headers);
        var contentType = TransportHeaders.GetContentType(headers) ?? "application/octet-stream";

        TransportHeaders.SetMetadata(headers, messageType, messageVersion, contentType);

        if(deliveryAttempt > 0) {
            headers["x-cqrs-delivery-attempts"] = deliveryAttempt.ToString(CultureInfo.InvariantCulture);
        }

        var tenantId = ReadHeader(headers, TransportHeaders.Tenant);
        var payload = message.Data?.ToByteArray() ?? [];
        var timestamp = message.PublishTime?.ToDateTimeOffset() ?? DateTimeOffset.UtcNow;
        var deliveryMode = string.Equals(ReadHeader(headers, TransportEnvelopeHeaders.DeliveryMode), "send", StringComparison.OrdinalIgnoreCase)
            ? TransportDeliveryMode.Send
            : TransportDeliveryMode.Publish;

        var messageId = ReadHeader(headers, TransportEnvelopeHeaders.MessageId);

        if(StringCompat.IsNullOrWhiteSpace(messageId)) {
            messageId = StringCompat.IsNullOrWhiteSpace(message.MessageId)
                ? Guid.NewGuid().ToString("N")
                : message.MessageId;
        }

        return new TransportEnvelope(
            messageId,
            messageType,
            contentType,
            payload,
            ReadHeader(headers, TransportEnvelopeHeaders.CorrelationId),
            ReadHeader(headers, TransportEnvelopeHeaders.CausationId),
            tenantId,
            ReadHeader(headers, TransportEnvelopeHeaders.PartitionKey),
            timestamp,
            headers,
            new TransportTopology(topic, topic, topic, topic),
            deliveryMode) {
            MessageVersion = messageVersion,
        };
    }

    private static string? ReadHeader(Dictionary<string, string> headers, string name) =>
        headers.TryGetValue(name, out var value) && !StringCompat.IsNullOrWhiteSpace(value) ? value : null;
}
