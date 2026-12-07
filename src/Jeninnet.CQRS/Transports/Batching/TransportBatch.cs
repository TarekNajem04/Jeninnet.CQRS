//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//
namespace Jeninnet.CQRS.Transports;

/// <summary>
/// A bounded, ordered set of envelopes delivered to one batch consumer in a single call.
/// </summary>
/// <remarks>
/// The order is the order the transport accepted the envelopes for this consumer; a broker that
/// preserves partition order preserves it here as well. The transport never includes more than
/// <see cref="BatchReceiveOptions.MaxBatchSize"/> envelopes, and every transport call receives at
/// least one envelope.
/// </remarks>
public sealed class TransportBatch {
    /// <summary>
    /// Initializes a batch from the supplied envelopes. The sequence is copied so later mutations
    /// by the transport cannot change the batch the handler observes.
    /// </summary>
    /// <param name="envelopes">The envelopes in delivery order; at least one is required.</param>
    /// <exception cref="ArgumentException"><paramref name="envelopes"/> is empty.</exception>
    public TransportBatch(IReadOnlyList<TransportEnvelope> envelopes) {
        Guard.NotNull(envelopes);

        if(envelopes.Count is 0) {
            throw new ArgumentException("A transport batch must contain at least one envelope.", nameof(envelopes));
        }

        Envelopes = [.. envelopes];
    }

    /// <summary>Gets the envelopes in delivery order.</summary>
    public IReadOnlyList<TransportEnvelope> Envelopes { get; }

    /// <summary>Gets the number of envelopes in the batch.</summary>
    public int Count => Envelopes.Count;
}
