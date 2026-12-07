//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//
using System.Text.Json;
using Jeninnet.CQRS.Transports;

namespace Jeninnet.CQRS.Transport.AzureStorageQueues;

/// <summary>
/// JSON wire shape for one queue message. The payload is base64 because the queue client uses
/// <see cref="Azure.Storage.Queues.QueueMessageEncoding.Base64"/>; the raw JSON before encoding is
/// bounded by <see cref="AzureStorageQueuesTransportOptions.MaxMessageBytes"/>.
/// </summary>
internal static class AzureQueueEnvelopeCodec {
    private static readonly JsonSerializerOptions _json = new() {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };

    public static byte[] Serialize(TransportEnvelope envelope, int maxBytes) {
        var wire = new WireEnvelope(
            envelope.MessageId,
            envelope.MessageType,
            envelope.ContentType,
            Convert.ToBase64String(envelope.Payload.ToArray()),
            envelope.CorrelationId,
            envelope.CausationId,
            envelope.TenantId,
            envelope.PartitionKey,
            envelope.Timestamp.ToUnixTimeMilliseconds(),
            CopyHeaders(envelope.Headers),
            envelope.Topology.Exchange,
            envelope.Topology.Queue,
            envelope.Topology.Topic,
            envelope.Topology.RoutingKey,
            (int)envelope.DeliveryMode,
            envelope.MessageVersion);

        var bytes = JsonSerializer.SerializeToUtf8Bytes(wire, _json);

        if(bytes.Length > maxBytes) {
            throw new ArgumentException(
                $"The queue envelope is {bytes.Length} bytes; the configured maximum is {maxBytes} bytes before base64 encoding.",
                nameof(envelope));
        }

        return bytes;
    }

    public static TransportEnvelope Deserialize(ReadOnlySpan<byte> payload) {
        var wire = JsonSerializer.Deserialize<WireEnvelope>(payload, _json)
            ?? throw new InvalidOperationException("The queue message did not contain a valid CQRS envelope.");

        return new TransportEnvelope(
            wire.MessageId,
            wire.MessageType,
            wire.ContentType,
            Convert.FromBase64String(wire.Payload),
            wire.CorrelationId,
            wire.CausationId,
            wire.TenantId,
            wire.PartitionKey,
            DateTimeOffset.FromUnixTimeMilliseconds(wire.TimestampUnixMilliseconds),
            wire.Headers ?? new Dictionary<string, string>(StringComparer.Ordinal),
            new TransportTopology(wire.Exchange, wire.Queue, wire.Topic, wire.RoutingKey),
            (TransportDeliveryMode)wire.DeliveryMode) {
            MessageVersion = wire.MessageVersion,
        };
    }

    private static Dictionary<string, string> CopyHeaders(IReadOnlyDictionary<string, string> headers) {
        var copy = new Dictionary<string, string>(headers.Count, StringComparer.Ordinal);

        foreach(var pair in headers) {
            copy[pair.Key] = pair.Value;
        }

        return copy;
    }

    private sealed record WireEnvelope(
        string MessageId,
        string MessageType,
        string ContentType,
        string Payload,
        string? CorrelationId,
        string? CausationId,
        string? TenantId,
        string? PartitionKey,
        long TimestampUnixMilliseconds,
        Dictionary<string, string>? Headers,
        string Exchange,
        string Queue,
        string Topic,
        string RoutingKey,
        int DeliveryMode,
        int MessageVersion);
}
