//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//
namespace Jeninnet.CQRS.Transports;

/// <summary>
/// Optional consumer contract for transports that can deliver several envelopes in one call.
/// Implement it when the cost of a transaction, a database round trip, or deserialization setup
/// should be amortized across a bounded batch.
/// </summary>
/// <remarks>
/// <para>
/// Implementations report one <see cref="TransportBatchItemResult"/> per envelope. A successful
/// item is acknowledged; a failed item may be retried or dead-lettered without replaying the
/// successful items. The transport owns batching, acknowledgement, and retry policy; the handler
/// owns the application transaction and must not assume exactly-once delivery.
/// </para>
/// <para>
/// This contract is transport-neutral and optional. A single-message
/// <see cref="IMessageTransportHandler"/> remains the default. Register a batch handler with
/// <c>AddCqrsBatchConsumer</c>; <see cref="BatchTransportHandler"/> exposes it to transports whose
/// consumer list is typed as <see cref="IMessageTransportHandler"/> and falls back to one-envelope
/// batches when the transport cannot batch.
/// </para>
/// </remarks>
public interface IMessageBatchTransportHandler {
    /// <summary>
    /// Gets the batch bounds. The transport validates the options before the first delivery and
    /// never hands over more than <see cref="BatchReceiveOptions.MaxBatchSize"/> envelopes.
    /// </summary>
    BatchReceiveOptions BatchOptions { get; }

    /// <summary>
    /// Handles one bounded batch in delivery order.
    /// </summary>
    /// <param name="batch">The envelopes to handle; never empty.</param>
    /// <param name="cancellationToken">Cancels the batch, for example when the transport stops.</param>
    /// <returns>One outcome per envelope, in the same order.</returns>
    Task<TransportBatchResult> HandleBatchAsync(TransportBatch batch, CancellationToken cancellationToken = default);
}
