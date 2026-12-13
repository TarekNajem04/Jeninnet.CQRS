//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//
namespace Jeninnet.CQRS.Transports;

/// <summary>
/// The background queue behind one in-memory batch consumer. It accumulates envelopes until the
/// configured size or timeout, invokes the batch handler, retries only the failed envelopes, and
/// records exhausted failures in the dead-letter store when one is available.
/// </summary>
internal sealed class InMemoryBatchPump : IDisposable {
    private readonly IMessageBatchTransportHandler _handler;
    private readonly BatchReceiveOptions _options;
    private readonly IDeadLetterStore? _deadLetters;
    private readonly TimeProvider _clock;
    private readonly Action<TransportBatchItemFaultEventArgs>? _onFault;
    private readonly Queue<TransportEnvelope> _pending = new();
    private readonly SemaphoreSlim _signal = new(0);
    private readonly Lock _sync = new();
    private CancellationTokenSource? _lifetime;
    private Task? _loop;
    private bool _disposed;

    public InMemoryBatchPump(
        IMessageBatchTransportHandler handler,
        IDeadLetterStore? deadLetters,
        TimeProvider clock,
        Action<TransportBatchItemFaultEventArgs>? onFault) {
        _handler = handler ?? throw new ArgumentNullException(nameof(handler));
        _options = handler.BatchOptions
            ?? throw new ArgumentException("The batch consumer must expose BatchOptions.", nameof(handler));
        _deadLetters = deadLetters;
        _clock = clock ?? throw new ArgumentNullException(nameof(clock));
        _onFault = onFault;
    }

    public void Validate() =>
        _options.Validate(_handler.GetType().Name);

    public void Start() {
        lock(_sync) {
            Guard.NotDisposed(_disposed, this);

            if(_loop is not null) {
                return;
            }

            _lifetime = new CancellationTokenSource();
            _loop = Task.Run(() => RunAsync(_lifetime.Token), CancellationToken.None);
        }
    }

    public void Enqueue(TransportEnvelope envelope) {
        Guard.NotNull(envelope);

        lock(_sync) {
            _pending.Enqueue(envelope);
        }

        _signal.Release();
    }

    public async Task StopAsync() {
        CancellationTokenSource? lifetime;
        Task? loop;

        lock(_sync) {
            lifetime = _lifetime;
            loop = _loop;
            _lifetime = null;
            _loop = null;
        }

        if(lifetime is null) {
            return;
        }

#if NET8_0_OR_GREATER
        await lifetime.CancelAsync().ConfigureAwait(false);
#else
        lifetime.Cancel();
#endif

        if(loop is not null) {
            try {
                await loop.ConfigureAwait(false);
            }
            catch(OperationCanceledException) {
                // Expected when the pump is stopped between batches.
            }
        }

        lifetime.Dispose();
    }

    /// <inheritdoc />
    public void Dispose() {
        if(_disposed) {
            return;
        }

        _disposed = true;
        StopAsync().GetAwaiter().GetResult();
        _signal.Dispose();
    }

    private async Task RunAsync(CancellationToken cancellationToken) {
        try {
            while(!cancellationToken.IsCancellationRequested) {
                await _signal.WaitAsync(cancellationToken).ConfigureAwait(false);
                var batch = await CollectAsync(cancellationToken).ConfigureAwait(false);

                if(batch.Count > 0) {
                    await ProcessAsync(batch, cancellationToken).ConfigureAwait(false);
                }
            }
        }
        catch(OperationCanceledException) when(cancellationToken.IsCancellationRequested) {
            // Shutdown: queued envelopes are abandoned, matching the non-durable in-memory transport.
        }
    }

    private async Task<List<TransportEnvelope>> CollectAsync(CancellationToken cancellationToken) {
        var batch = new List<TransportEnvelope>(_options.MaxBatchSize);

        if(!TryDequeue(out var first)) {
            return batch;
        }

        batch.Add(first!);

        if(batch.Count >= _options.MaxBatchSize) {
            return batch;
        }

        var deadline = DateTimeOffset.UtcNow + _options.BatchTimeout;

        while(batch.Count < _options.MaxBatchSize) {
            var remaining = deadline - DateTimeOffset.UtcNow;

            if(remaining <= TimeSpan.Zero) {
                break;
            }

            if(!await _signal.WaitAsync(remaining, cancellationToken).ConfigureAwait(false)) {
                break;
            }

            if(TryDequeue(out var next)) {
                batch.Add(next!);
            }
        }

        return batch;
    }

    private async Task ProcessAsync(List<TransportEnvelope> batch, CancellationToken cancellationToken) {
        var pending = batch;

        for(var attempt = 1; attempt <= _options.Retry.MaxAttempts && !cancellationToken.IsCancellationRequested; attempt++) {
            var result = await InvokeAsync(pending, cancellationToken).ConfigureAwait(false);

            if(result is null) {
                return;
            }

            var failures = CollectFailures(pending, result);

            if(failures.Count is 0) {
                return;
            }

            if(attempt >= _options.Retry.MaxAttempts) {
                await RecordFailuresAsync(failures, cancellationToken).ConfigureAwait(false);

                return;
            }

            if(!await DelayBeforeRetryAsync(attempt, cancellationToken).ConfigureAwait(false)) {
                return;
            }

            pending = [.. failures.Select(static failure => failure.Key)];
        }
    }

    private List<KeyValuePair<TransportEnvelope, Exception>> CollectFailures(List<TransportEnvelope> pending, TransportBatchResult result) {
        var failures = new List<KeyValuePair<TransportEnvelope, Exception>>();

        for(var index = 0; index < pending.Count; index++) {
            var item = result.Items[index];

            if(!item.Succeeded) {
                failures.Add(new KeyValuePair<TransportEnvelope, Exception>(
                    pending[index],
                    item.Error ?? new InvalidOperationException(
                        $"Batch consumer '{_handler.GetType().Name}' failed envelope '{pending[index].MessageId}' without supplying an error.")));
            }
        }

        return failures;
    }

    private async Task RecordFailuresAsync(List<KeyValuePair<TransportEnvelope, Exception>> failures, CancellationToken cancellationToken) {
        foreach(var failure in failures) {
            await RecordFailureAsync(failure.Key, failure.Value, cancellationToken).ConfigureAwait(false);
        }
    }

    private async Task<bool> DelayBeforeRetryAsync(int attempt, CancellationToken cancellationToken) {
        try {
            await Task.Delay(_options.Retry.GetDelay(attempt), cancellationToken).ConfigureAwait(false);

            return true;
        }
        catch(OperationCanceledException) when(cancellationToken.IsCancellationRequested) {
            return false;
        }
    }

    private async Task<TransportBatchResult?> InvokeAsync(List<TransportEnvelope> pending, CancellationToken cancellationToken) {
        try {
            var result = await _handler
                .HandleBatchAsync(new TransportBatch(pending), cancellationToken)
                .ConfigureAwait(false);

            if(result is null) {
                throw new InvalidOperationException($"Batch consumer '{_handler.GetType().Name}' returned a null result.");
            }

            if(result.Items.Count != pending.Count) {
                throw new InvalidOperationException(
                    $"Batch consumer '{_handler.GetType().Name}' returned {result.Items.Count} results for {pending.Count} envelopes.");
            }

            return result;
        }
        catch(OperationCanceledException) when(cancellationToken.IsCancellationRequested) {
            return null;
        }
        catch(Exception error) {
            return TransportBatchResult.AllFailed(pending.Count, error);
        }
    }

    private async Task RecordFailureAsync(TransportEnvelope envelope, Exception error, CancellationToken cancellationToken) {
        var failedAtUtc = _clock.GetUtcNow();

        if(_deadLetters is not null) {
            try {
                await _deadLetters
                    .RecordAsync(new TransportEnvelopeDeadLetter(envelope), error, failedAtUtc, cancellationToken)
                    .ConfigureAwait(false);

                return;
            }
            catch(OperationCanceledException) when(cancellationToken.IsCancellationRequested) {
                return;
            }
            catch(Exception storeError) {
                error = new AggregateException(
                    $"The dead-letter store could not record envelope '{envelope.MessageId}'.",
                    error,
                    storeError);
            }
        }

        _onFault?.Invoke(new TransportBatchItemFaultEventArgs(envelope, error, failedAtUtc));
    }

    private bool TryDequeue(out TransportEnvelope? envelope) {
        lock(_sync) {
            if(_pending.Count > 0) {
                envelope = _pending.Dequeue();

                return true;
            }

            envelope = null;

            return false;
        }
    }
}
