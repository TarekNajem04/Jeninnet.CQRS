//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//
namespace Jeninnet.CQRS.DeferredDelivery;

/// <summary>
/// Optional capability for durable envelopes that preserve the producer's W3C trace context.
/// The value is the opaque encoding produced by
/// <see cref="Transports.TransportTraceContext.Capture"/>; stores persist it verbatim and restore
/// it when rebuilding the envelope.
/// </summary>
public interface ITraceContextCarrier {
    /// <summary>
    /// Gets the encoded trace context, or <see langword="null"/> when the row was created
    /// without an active trace.
    /// </summary>
    string? TraceContext { get; }

    /// <summary>Returns a copy of this envelope carrying <paramref name="traceContext"/>.</summary>
    /// <param name="traceContext">The encoded trace context, or <see langword="null"/> to clear it.</param>
    IDeferredEnvelope WithTraceContext(string? traceContext);
}
