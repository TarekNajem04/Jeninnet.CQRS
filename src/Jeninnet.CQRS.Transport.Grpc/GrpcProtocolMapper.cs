//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//
namespace Jeninnet.CQRS.Transport.Grpc;

/// <summary>Maps canonical envelopes to the generated gRPC protocol and back.</summary>
internal static class GrpcProtocolMapper {
    /// <summary>Creates the unary request for an outgoing envelope.</summary>
    public static TransportRequest ToRequest(TransportEnvelope envelope) {
        Guard.NotNull(envelope);

        var request = new TransportRequest {
            MessageId = envelope.MessageId,
            MessageType = envelope.MessageType,
            ContentType = envelope.ContentType,
            Payload = ByteString.CopyFrom(envelope.Payload.ToArray()),
            CorrelationId = envelope.CorrelationId ?? string.Empty,
            CausationId = envelope.CausationId ?? string.Empty,
            TenantId = envelope.TenantId ?? string.Empty,
            PartitionKey = envelope.PartitionKey ?? string.Empty,
            Timestamp = Timestamp.FromDateTimeOffset(envelope.Timestamp),
            MessageVersion = envelope.MessageVersion,
            DeliveryMode = envelope.DeliveryMode is TransportDeliveryMode.Send ? "send" : "publish",
            Subject = envelope.Topology.Topic,
        };

        foreach(var header in envelope.Headers) {
            request.Headers[header.Key] = header.Value;
        }

        return request;
    }

    /// <summary>Rebuilds the canonical envelope received from the stream.</summary>
    public static TransportEnvelope FromRequest(TransportRequest request) {
        Guard.NotNull(request);

        var headers = new Dictionary<string, string>(StringComparer.Ordinal);

        foreach(var header in request.Headers) {
            headers[header.Key] = header.Value;
        }

        var messageType = request.MessageType ?? string.Empty;
        var subject = string.IsNullOrWhiteSpace(request.Subject) ? messageType : request.Subject;
        var deliveryMode = string.Equals(request.DeliveryMode, "send", StringComparison.Ordinal)
            ? TransportDeliveryMode.Send
            : TransportDeliveryMode.Publish;
        var topology = new TransportTopology(subject, subject, subject, subject);
        var timestamp = request.Timestamp?.ToDateTimeOffset() ?? DateTimeOffset.UtcNow;

        return new TransportEnvelope(
            string.IsNullOrWhiteSpace(request.MessageId) ? Guid.NewGuid().ToString("N") : request.MessageId,
            messageType,
            request.ContentType ?? string.Empty,
            request.Payload.ToByteArray(),
            NullIfEmpty(request.CorrelationId),
            NullIfEmpty(request.CausationId),
            NullIfEmpty(request.TenantId),
            NullIfEmpty(request.PartitionKey),
            timestamp,
            headers,
            topology,
            deliveryMode) {
            MessageVersion = request.MessageVersion < 1 ? 1 : request.MessageVersion,
        };
    }

    private static string? NullIfEmpty(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value;
}
