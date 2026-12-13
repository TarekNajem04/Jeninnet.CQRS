//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//
namespace Jeninnet.CQRS.Idempotency.EntityFrameworkCore;

/// <summary>
/// Rebuilds notification and command envelopes for the EF Core outbox. Runtime type resolution
/// lives in this package (outside the NativeAOT story); rows whose message type no longer resolves
/// are surfaced as ghosts so the store can move them to dead letters.
/// </summary>
internal static class OutboxEnvelopeSerializer {
    /// <summary>
    /// Rebuilds a closed outbox envelope, or returns <see langword="null"/> for ghosts.
    /// </summary>
    [System.Diagnostics.CodeAnalysis.SuppressMessage(
        "Major Code Smell",
        "S107:Methods should not have too many parameters",
        Justification = "Internal factory maps the outbox row columns one-to-one; the optional values are the row projection.")]
    internal static IDeferredEnvelope? Rebuild(
        string messageTypeName,
        ReadOnlySpan<byte> payload,
        DateTimeOffset stagedAtUtc,
        IMessageSerializer serializer,
        string? tenantId = null,
        string? traceContext = null,
        int? deliveryMode = null,
        int version = 1) {
        var messageType = Type.GetType(messageTypeName, throwOnError: false);

        if(messageType is null ||
           (!typeof(INotification).IsAssignableFrom(messageType) &&
            !typeof(ICommand).IsAssignableFrom(messageType))) {
            return null;
        }

        object? message;
        try {
            message = serializer.Deserialize(payload, messageType);
        }
        catch(JsonException) {
            return null;
        }

        if(message is null) {
            return null;
        }

        IDeferredEnvelope envelope;

        if(typeof(INotification).IsAssignableFrom(messageType)) {
            var envelopeType = typeof(OutboxNotification<>).MakeGenericType(messageType);
            envelope = (IDeferredEnvelope)Activator.CreateInstance(envelopeType, message, stagedAtUtc, tenantId)!;
        } else {
            var mode = deliveryMode == (int)TransportDeliveryMode.Publish
                ? TransportDeliveryMode.Publish
                : TransportDeliveryMode.Send;
            var envelopeType = typeof(OutboxCommand<>).MakeGenericType(messageType);
            envelope = (IDeferredEnvelope)Activator.CreateInstance(envelopeType, message, stagedAtUtc, mode, version, tenantId)!;
        }

        return string.IsNullOrWhiteSpace(traceContext)
            ? envelope
            : ((ITraceContextCarrier)envelope).WithTraceContext(traceContext);
    }
}
