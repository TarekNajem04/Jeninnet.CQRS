//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//
namespace Jeninnet.CQRS.Transports;

/// <summary>
/// Adapts a batch consumer to the single-message consumer list used by every transport, and can
/// also wrap an existing single-message handler so the transport may deliver several envelopes
/// per call.
/// </summary>
/// <remarks>
/// <para>
/// Transports that support batching detect <see cref="IMessageBatchTransportHandler"/> on the
/// registered handler and use <see cref="HandleBatchAsync"/>. Transports that do not support
/// batching call <see cref="HandleAsync"/> for each envelope; the adapter still presents a
/// one-envelope batch, so the same handler works everywhere without a second registration path.
/// </para>
/// <para>
/// When wrapping a single-message handler, the adapter invokes it once per envelope in delivery
/// order and turns each exception into a per-item failure. Supplying a
/// <see cref="ReceiveFilterPipeline"/> preserves endpoint filters, retry, and consumption timeout
/// for every item. A filter that drops a delivery counts as a successful item because the
/// transport must acknowledge it.
/// </para>
/// </remarks>
public sealed class BatchTransportHandler : IMessageTransportHandler, IMessageBatchTransportHandler {
    private readonly IMessageBatchTransportHandler? _batch;
    private readonly IMessageTransportHandler? _single;
    private readonly ReceiveFilterPipeline? _pipeline;

    /// <summary>
    /// Initializes an adapter for a batch-aware consumer. The handler owns the batch options.
    /// </summary>
    /// <param name="handler">The batch consumer.</param>
    /// <exception cref="ArgumentException">The handler does not expose batch options.</exception>
    public BatchTransportHandler(IMessageBatchTransportHandler handler) {
        Guard.NotNull(handler);

        _batch = handler;
        BatchOptions = handler.BatchOptions
            ?? throw new ArgumentException("The batch consumer must expose BatchOptions.", nameof(handler));
    }

    /// <summary>
    /// Initializes an adapter that presents an existing single-message handler to a batching
    /// transport.
    /// </summary>
    /// <param name="handler">The existing consumer.</param>
    /// <param name="options">The batch bounds and retry policy.</param>
    /// <param name="pipeline">
    /// The shared receive pipeline, or <see langword="null"/> to invoke the handler directly.
    /// </param>
    public BatchTransportHandler(
        IMessageTransportHandler handler,
        BatchReceiveOptions options,
        ReceiveFilterPipeline? pipeline = null) {
        Guard.NotNull(handler);
        Guard.NotNull(options);

        _single = handler;
        BatchOptions = options;
        _pipeline = pipeline;
    }

    /// <inheritdoc />
    public BatchReceiveOptions BatchOptions { get; }

    /// <inheritdoc />
    public async Task<TransportBatchResult> HandleBatchAsync(TransportBatch batch, CancellationToken cancellationToken = default) {
        Guard.NotNull(batch);

        var result = _batch is not null
            ? await _batch.HandleBatchAsync(batch, cancellationToken).ConfigureAwait(false)
            : await HandleSingleHandlerBatchAsync(batch, cancellationToken).ConfigureAwait(false);
        var handlerName = (_batch ?? (object?)_single)?.GetType().Name ?? "batch consumer";

        if(result is null) {
            throw new InvalidOperationException($"Batch consumer '{handlerName}' returned a null result.");
        }

        if(result.Items.Count != batch.Count) {
            throw new InvalidOperationException(
                $"Batch consumer '{handlerName}' returned {result.Items.Count} results for {batch.Count} envelopes.");
        }

        return result;
    }

    /// <inheritdoc />
    public async Task HandleAsync(TransportEnvelope envelope, CancellationToken cancellationToken = default) {
        Guard.NotNull(envelope);

        var result = await HandleBatchAsync(new TransportBatch([envelope]), cancellationToken).ConfigureAwait(false);
        var item = result.Items[0];

        if(!item.Succeeded) {
            throw item.Error
                ?? new InvalidOperationException($"The batch consumer failed envelope '{envelope.MessageId}' without supplying an error.");
        }
    }

    private async Task<TransportBatchResult> HandleSingleHandlerBatchAsync(TransportBatch batch, CancellationToken cancellationToken) {
        var results = new TransportBatchItemResult[batch.Count];

        for(var index = 0; index < batch.Count; index++) {
            try {
                if(_pipeline is null) {
                    await _single!.HandleAsync(batch.Envelopes[index], cancellationToken).ConfigureAwait(false);
                } else {
                    await _pipeline.HandleAsync(_single!, batch.Envelopes[index], cancellationToken).ConfigureAwait(false);
                }

                results[index] = TransportBatchItemResult.Success(index);
            }
            catch(OperationCanceledException) when(cancellationToken.IsCancellationRequested) {
                throw;
            }
            catch(Exception error) {
                results[index] = TransportBatchItemResult.Failure(index, error);
            }
        }

        return TransportBatchResult.Create(results);
    }
}
