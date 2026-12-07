//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//
namespace Jeninnet.CQRS.Transports;

/// <summary>
/// Raised when an in-memory batch consumer has exhausted its retry policy and no dead-letter
/// store accepted the failure. The event is the last observation point before the envelope is
/// abandoned by the in-memory transport.
/// </summary>
public sealed class TransportBatchItemFaultEventArgs : EventArgs {
    /// <summary>Initializes the event arguments.</summary>
    /// <param name="envelope">The envelope that could not be handled.</param>
    /// <param name="error">The last failure.</param>
    /// <param name="failedAtUtc">When the failure was observed, in UTC.</param>
    public TransportBatchItemFaultEventArgs(TransportEnvelope envelope, Exception error, DateTimeOffset failedAtUtc) {
        Envelope = envelope ?? throw new ArgumentNullException(nameof(envelope));
        Error = error ?? throw new ArgumentNullException(nameof(error));
        FailedAtUtc = failedAtUtc;
    }

    /// <summary>Gets the envelope that could not be handled.</summary>
    public TransportEnvelope Envelope { get; }

    /// <summary>Gets the last failure.</summary>
    public Exception Error { get; }

    /// <summary>Gets when the failure was observed, in UTC.</summary>
    public DateTimeOffset FailedAtUtc { get; }
}
