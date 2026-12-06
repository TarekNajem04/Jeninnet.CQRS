//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//
namespace Jeninnet.CQRS.Diagnostics;

/// <summary>
/// Starts consumer spans on the shared CQRS activity source, restoring the remote parent and
/// baggage carried by an envelope. Returns <see langword="null"/> when tracing is disabled or the
/// source has no listener, so untraced hosts pay only one option check.
/// </summary>
internal sealed class CqrsTransportTracing(IOptions<CqrsDiagnosticsOptions> options) : ITransportTracing {
    private readonly bool _enabled = (options ?? throw new ArgumentNullException(nameof(options))).Value.EnableTracing;

    /// <inheritdoc />
    public Activity? StartConsume(TransportEnvelope envelope) {
        Guard.NotNull(envelope);

        return Start(
            envelope.MessageType,
            envelope.Headers,
            envelope.MessageId,
            envelope.CorrelationId,
            envelope.TenantId,
            DestinationOf(envelope.Topology));
    }

    /// <inheritdoc />
    public Activity? StartConsume(string messageType, string? traceContext) =>
        Start(
            messageType,
            TransportTraceContext.Decode(traceContext),
            messageId: null,
            correlationId: null,
            tenantId: null,
            destination: null);

    private Activity? Start(
        string messageType,
        IReadOnlyDictionary<string, string>? headers,
        string? messageId,
        string? correlationId,
        string? tenantId,
        string? destination) {
        if(!_enabled) {
            return null;
        }

        var activity = TransportTraceContext.TryGetParent(headers, out var parent)
            ? CqrsDiagnostics.ActivitySource.StartActivity(
                CqrsDiagnosticNames.CONSUME_ACTIVITY,
                ActivityKind.Consumer,
                parent,
                tags: null)
            : CqrsDiagnostics.ActivitySource.StartActivity(
                CqrsDiagnosticNames.CONSUME_ACTIVITY,
                ActivityKind.Consumer);

        if(activity is null) {
            return null;
        }

        activity.SetTag(CqrsDiagnosticNames.MESSAGE_TYPE_TAG, messageType);
        activity.SetTag(CqrsDiagnosticNames.MESSAGING_OPERATION_TAG, "process");

        if(!StringCompat.IsNullOrWhiteSpace(messageId)) {
            activity.SetTag(CqrsDiagnosticNames.MESSAGING_MESSAGE_ID_TAG, messageId);
        }

        if(!StringCompat.IsNullOrWhiteSpace(destination)) {
            activity.SetTag(CqrsDiagnosticNames.MESSAGING_DESTINATION_TAG, destination);
        }

        if(!StringCompat.IsNullOrWhiteSpace(correlationId)) {
            activity.SetTag(CqrsDiagnosticNames.CORRELATION_ID_TAG, correlationId);
        }

        if(!StringCompat.IsNullOrWhiteSpace(tenantId)) {
            activity.SetTag(CqrsDiagnosticNames.TENANT_TAG, tenantId);
        }

        foreach(var pair in TransportTraceContext.EnumerateBaggage(headers)) {
            activity.SetBaggage(pair.Key, pair.Value);
        }

        return activity;
    }

    private static string? DestinationOf(TransportTopology topology) {
        if(!StringCompat.IsNullOrWhiteSpace(topology.Queue)) {
            return topology.Queue;
        }

        if(!StringCompat.IsNullOrWhiteSpace(topology.Topic)) {
            return topology.Topic;
        }

        if(!StringCompat.IsNullOrWhiteSpace(topology.Exchange)) {
            return topology.Exchange;
        }

        return StringCompat.IsNullOrWhiteSpace(topology.RoutingKey) ? null : topology.RoutingKey;
    }
}
