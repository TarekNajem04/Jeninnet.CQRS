//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//
using System.Text.Json;
using System.Text.Json.Serialization;
using Jeninnet.CQRS.Serialization;

namespace Jeninnet.CQRS.Sample.AotTransportProbe;

/// <summary>A tiny payload used only to keep the serializer path in the trim graph.</summary>
public sealed record ProbeMessage(string Value);

/// <summary>Source-generated JSON context for the AOT transport probe.</summary>
[JsonSerializable(typeof(ProbeMessage))]
internal sealed partial class ProbeJsonContext : JsonSerializerContext;

/// <summary>
/// Trim-safe serializer for the probe. The default reflection serializer is intentionally
/// replaced here so the publish proves the transport package's graph, not the core default
/// serializer's reflection path.
/// </summary>
internal sealed class AotProbeSerializer : IMessageSerializer {
    /// <inheritdoc />
    public string ContentType => "application/json";

    /// <inheritdoc />
    public byte[] Serialize(object message, Type messageType) {
        if(message is ProbeMessage probe) {
            return JsonSerializer.SerializeToUtf8Bytes(probe, ProbeJsonContext.Default.ProbeMessage);
        }

        throw new NotSupportedException($"The AOT probe only serializes {nameof(ProbeMessage)}.");
    }

    /// <inheritdoc />
    public object? Deserialize(ReadOnlySpan<byte> payload, Type messageType) {
        if(messageType == typeof(ProbeMessage)) {
            return JsonSerializer.Deserialize(payload, ProbeJsonContext.Default.ProbeMessage);
        }

        throw new NotSupportedException($"The AOT probe only deserializes {nameof(ProbeMessage)}.");
    }
}
