//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//
namespace Jeninnet.CQRS.Transport.Contracts;

/// <summary>
/// Records every batch a transport delivers and can fail selected envelopes once so the contract
/// suite can prove that successful siblings are not replayed.
/// </summary>
public sealed class TransportBatchProbe : IMessageBatchTransportHandler {
    private readonly Lock _sync = new();
    private readonly List<TransportEnvelope> _received = [];
    private readonly List<IReadOnlyList<TransportEnvelope>> _batches = [];
    private readonly HashSet<string> _failed = new(StringComparer.Ordinal);

    /// <summary>Initializes the probe with the batch bounds it advertises to the transport.</summary>
    /// <param name="options">The batch bounds and retry policy.</param>
    public TransportBatchProbe(BatchReceiveOptions options) {
        BatchOptions = options ?? throw new ArgumentNullException(nameof(options));
    }

    /// <inheritdoc />
    public BatchReceiveOptions BatchOptions { get; }

    /// <summary>
    /// Gets a predicate that makes the probe fail an envelope the first time it is seen. The
    /// message id is remembered, so a retry succeeds unless the predicate rejects it again.
    /// </summary>
    public Func<TransportEnvelope, bool>? FailOnceWhen { get; set; }

    /// <summary>Gets a snapshot of every envelope delivered, across all batches.</summary>
    public IReadOnlyList<TransportEnvelope> Received {
        get {
            lock(_sync) {
                return [.. _received];
            }
        }
    }

    /// <summary>Gets a snapshot of the batch shapes, in delivery order.</summary>
    public IReadOnlyList<IReadOnlyList<TransportEnvelope>> Batches {
        get {
            lock(_sync) {
                return [.. _batches];
            }
        }
    }

    /// <inheritdoc />
    public Task<TransportBatchResult> HandleBatchAsync(TransportBatch batch, CancellationToken cancellationToken = default) {
        ArgumentNullException.ThrowIfNull(batch);

        var results = new TransportBatchItemResult[batch.Count];

        lock(_sync) {
            _batches.Add([.. batch.Envelopes]);

            for(var index = 0; index < batch.Count; index++) {
                var envelope = batch.Envelopes[index];
                _received.Add(envelope);

                results[index] = FailOnceWhen is not null && FailOnceWhen(envelope) && _failed.Add(envelope.MessageId)
                    ? TransportBatchItemResult.Failure(
                        index,
                        new InvalidOperationException($"The batch probe rejected '{envelope.MessageId}' once."))
                    : TransportBatchItemResult.Success(index);
            }
        }

        return Task.FromResult(TransportBatchResult.Create(results));
    }
}
