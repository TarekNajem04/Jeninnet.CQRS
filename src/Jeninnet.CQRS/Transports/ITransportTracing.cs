//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//
namespace Jeninnet.CQRS.Transports;

/// <summary>
/// Starts consumer spans for transports and durable dispatch paths. Implemented by
/// <c>Jeninnet.CQRS.Diagnostics</c> so tracing stays opt-in and respects
/// <c>CqrsDiagnosticsOptions.EnableTracing</c>; absent registration is a no-op.
/// </summary>
public interface ITransportTracing {
    /// <summary>
    /// Starts a consumer activity for a delivered envelope, restoring its remote parent and
    /// baggage. Returns <see langword="null"/> when tracing is disabled or not sampled.
    /// </summary>
    /// <param name="envelope">The delivered envelope.</param>
    Activity? StartConsume(TransportEnvelope envelope);

    /// <summary>
    /// Starts a consumer activity for a durable dispatch (outbox, deferred, recurring, or
    /// scheduler) that carries an encoded trace context instead of a transport envelope.
    /// </summary>
    /// <param name="messageType">The message type full name.</param>
    /// <param name="traceContext">The encoded context from <see cref="TransportTraceContext.Capture"/>.</param>
    Activity? StartConsume(string messageType, string? traceContext);
}
