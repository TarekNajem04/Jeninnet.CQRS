//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//

namespace Jeninnet.CQRS.Transport.AzureStorageQueues;

/// <summary>
/// Azure Storage Queues transport: one base64 JSON envelope per message, one queue per registered
/// handler, visibility timeout on receive, dequeue-count poison handling, and the shared CQRS
/// dead-letter store. Delivery is at-least-once.
/// </summary>
public sealed class AzureStorageQueuesTransport : IMessageTransport, IAsyncDisposable, IDisposable {
    private readonly AzureStorageQueuesTransportOptions _options;
    private readonly IMessageTransportHandler[] _handlers;
    private readonly IDeadLetterStore _deadLetters;
    private readonly ReceiveFilterPipeline? _receivePipeline;
    private readonly MessageObserverInvoker? _observers;
    private readonly TransportEnvelopeBuilder _envelopes;
    private readonly QueueClient[] _clients;
    private readonly Lock _sync = new();

    private CancellationTokenSource? _lifetime;
    private Task[] _loops = [];
    private volatile bool _started;
    private volatile bool _stopping;
    private bool _disposed;

    /// <summary>Initializes the transport from options and the registered consumer handlers.</summary>
    /// <param name="options">Connection, queue naming, visibility, and retry options.</param>
    /// <param name="serializer">The payload serializer used to build envelopes.</param>
    /// <param name="handlers">Consumer handlers; each handler owns one queue.</param>
    /// <param name="namingConvention">Supplies the default queue prefix.</param>
    /// <param name="deadLetters">Receives poison envelopes after the dequeue limit.</param>
    /// <param name="receivePipeline">Applies endpoint filters, retry, and consumption timeout.</param>
    /// <param name="observers">Send, publish, and consume observers.</param>
    public AzureStorageQueuesTransport(
        IOptions<AzureStorageQueuesTransportOptions> options,
        IMessageSerializer serializer,
        IEnumerable<IMessageTransportHandler> handlers,
        TransportNamingConvention namingConvention,
        IDeadLetterStore deadLetters,
        ReceiveFilterPipeline? receivePipeline = null,
        MessageObserverInvoker? observers = null) {
        Guard.NotNull(options);
        Guard.NotNull(namingConvention);

        _options = Validate(options.Value);
        _handlers = handlers?.ToArray() ?? [];
        _deadLetters = deadLetters ?? throw new ArgumentNullException(nameof(deadLetters));
        _receivePipeline = receivePipeline;
        _observers = observers;
        _envelopes = TransportEnvelopeBuilders.ForBroker(
            serializer ?? throw new ArgumentNullException(nameof(serializer)),
            namingConvention.Describe);

        var prefix = StringCompat.IsNullOrWhiteSpace(_options.QueuePrefix) ? namingConvention.Prefix : _options.QueuePrefix;
        var count = Math.Max(_handlers.Length, 1);
        _clients = new QueueClient[count];

        for(var index = 0; index < count; index++) {
            var queueName = QueueName(prefix, index);
            _clients[index] = new QueueClient(
                _options.ConnectionString,
                queueName,
                new QueueClientOptions(QueueClientOptions.ServiceVersion.V2023_11_03) {
                    MessageEncoding = QueueMessageEncoding.Base64,
                });
        }
    }

    /// <inheritdoc />
    public async Task StartAsync(CancellationToken cancellationToken = default) {
        CancellationTokenSource lifetime;
        var loops = new List<Task>();

        lock(_sync) {
            Guard.NotDisposed(_disposed, this);

            if(_started) {
                return;
            }

            _started = true;
            _stopping = false;
            _lifetime = new CancellationTokenSource();
            lifetime = _lifetime;
        }

        try {
            if(_options.EnsureQueues) {
                foreach(var client in _clients) {
                    await client.CreateIfNotExistsAsync(cancellationToken: cancellationToken).ConfigureAwait(false);
                }
            }

            for(var index = 0; index < _handlers.Length; index++) {
                var handlerIndex = index;
                var handler = _handlers[index];
                loops.Add(Task.Run(() => ReceiveLoopAsync(handlerIndex, handler, lifetime.Token), CancellationToken.None));
            }

            lock(_sync) {
                if(_stopping) {
                    throw new OperationCanceledException("The Azure Storage Queues transport stopped while starting.");
                }

                _loops = [.. loops];
            }
        }
        catch {
            lock(_sync) {
                _started = false;
                _stopping = true;
                _lifetime?.Dispose();
                _lifetime = null;
            }

            throw;
        }
    }

    /// <inheritdoc />
    public async Task StopAsync(CancellationToken cancellationToken = default) {
        CancellationTokenSource? lifetime;
        Task[] loops;

        lock(_sync) {
            _stopping = true;
            _started = false;
            lifetime = _lifetime;
            loops = _loops;
            _lifetime = null;
            _loops = [];
        }

#if NET8_0_OR_GREATER
        if(lifetime is not null) {
            await lifetime.CancelAsync().ConfigureAwait(false);
        }
#else
        lifetime?.Cancel();
#endif

        try {
            if(loops.Length > 0) {
                try {
                    await Task.WhenAll(loops).WaitAsync(TimeSpan.FromSeconds(10), cancellationToken).ConfigureAwait(false);
                }
                catch {
                    // Shutdown is best effort; the cancellation token unblocks the loops.
                }
            }
        }
        finally {
            lifetime?.Dispose();
        }
    }

    /// <inheritdoc />
    public Task SendAsync(object message, Type messageType, TransportMessageOptions? options = null, CancellationToken cancellationToken = default) {
        EnsureStarted();
        var envelope = _envelopes.Create(message, messageType, options, TransportDeliveryMode.Send);

        return TransportOperation.SendAsync(
            _observers,
            message,
            messageType,
            envelope,
            ct => SendToQueuesAsync([_clients[0]], envelope, options, ct),
            cancellationToken);
    }

    /// <inheritdoc />
    public Task PublishAsync(object message, Type messageType, TransportMessageOptions? options = null, CancellationToken cancellationToken = default) {
        EnsureStarted();
        var envelope = _envelopes.Create(message, messageType, options, TransportDeliveryMode.Publish);
        var clients = _handlers.Length == 0 ? new[] { _clients[0] } : _clients;

        return TransportOperation.PublishAsync(
            _observers,
            message,
            messageType,
            envelope,
            ct => SendToQueuesAsync(clients, envelope, options, ct),
            cancellationToken);
    }

    /// <inheritdoc />
    public async ValueTask DisposeAsync() {
        lock(_sync) {
            if(_disposed) {
                return;
            }

            _disposed = true;
        }

        await StopAsync(CancellationToken.None).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public void Dispose() =>
        DisposeAsync().AsTask().GetAwaiter().GetResult();

    private async Task SendToQueuesAsync(
        IReadOnlyList<QueueClient> clients,
        TransportEnvelope envelope,
        TransportMessageOptions? options,
        CancellationToken cancellationToken) {
        var payload = AzureQueueEnvelopeCodec.Serialize(envelope, _options.MaxMessageBytes);
        TimeSpan? visibility = null;

        if(options?.ScheduledEnqueueTimeUtc is { } scheduled && scheduled > DateTimeOffset.UtcNow) {
            visibility = scheduled - DateTimeOffset.UtcNow;
        }

        foreach(var client in clients) {
            await client.SendMessageAsync(
                BinaryData.FromBytes(payload),
                visibilityTimeout: visibility,
                timeToLive: null,
                cancellationToken: cancellationToken).ConfigureAwait(false);
        }
    }

    private async Task ReceiveLoopAsync(int handlerIndex, IMessageTransportHandler handler, CancellationToken cancellationToken) {
        var client = _clients[handlerIndex];

        while(!cancellationToken.IsCancellationRequested) {
            try {
                var response = await client.ReceiveMessageAsync(_options.VisibilityTimeout, cancellationToken).ConfigureAwait(false);
                var message = response.Value;

                if(message is null) {
                    await Task.Delay(_options.PollInterval, cancellationToken).ConfigureAwait(false);

                    continue;
                }

                await ProcessAsync(client, message, handler, cancellationToken).ConfigureAwait(false);
            }
            catch(OperationCanceledException) when(cancellationToken.IsCancellationRequested) {
                return;
            }
            catch(RequestFailedException) {
                await Task.Delay(_options.PollInterval, cancellationToken).ConfigureAwait(false);
            }
        }
    }

    private async Task ProcessAsync(QueueClient client, QueueMessage message, IMessageTransportHandler handler, CancellationToken cancellationToken) {
        TransportEnvelope envelope;

        try {
            envelope = AzureQueueEnvelopeCodec.Deserialize(message.Body.ToArray());
        }
        catch(Exception exception) when(exception is JsonException or FormatException or InvalidOperationException) {
            await DeadLetterAsync(client, message, null, exception, cancellationToken).ConfigureAwait(false);

            return;
        }

        try {
            if(_receivePipeline is null) {
                await handler.HandleAsync(envelope, cancellationToken).ConfigureAwait(false);
            } else {
                await _receivePipeline.HandleAsync(handler, envelope, cancellationToken).ConfigureAwait(false);
            }
        }
        catch(OperationCanceledException) when(cancellationToken.IsCancellationRequested) {
            throw;
        }
        catch(Exception exception) {
            if(message.DequeueCount >= _options.MaxDeliveryCount) {
                await DeadLetterAsync(client, message, envelope, exception, cancellationToken).ConfigureAwait(false);

                return;
            }

            await client.UpdateMessageAsync(
                message.MessageId,
                message.PopReceipt,
                (BinaryData?)null,
                _options.RetryDelay,
                cancellationToken).ConfigureAwait(false);

            return;
        }

        // Deletion is not part of the handler transaction: a failed delete means the queue will
        // redeliver an already-handled message (at-least-once), never that the handler failed.
        try {
            await client.DeleteMessageAsync(message.MessageId, message.PopReceipt, cancellationToken).ConfigureAwait(false);
        }
        catch(OperationCanceledException) when(cancellationToken.IsCancellationRequested) {
            throw;
        }
        catch {
            await UpdateVisibilityAsync(client, message, cancellationToken).ConfigureAwait(false);
        }
    }

    private async Task DeadLetterAsync(QueueClient client, QueueMessage message, TransportEnvelope? envelope, Exception exception, CancellationToken cancellationToken) {
        var recorded = false;

        try {
            if(envelope is not null) {
                await _deadLetters.RecordAsync(
                    new TransportEnvelopeDeadLetter(envelope),
                    exception,
                    DateTimeOffset.UtcNow,
                    CancellationToken.None).ConfigureAwait(false);
            } else {
                // A body that cannot be decoded has no command or envelope to replay. Record the
                // decode failure instead of deleting the poison with no trace.
                await _deadLetters.RecordAsync(
                    new UnresolvedCommandEnvelope("corrupt-broker-envelope", DateTimeOffset.UtcNow, null),
                    exception,
                    DateTimeOffset.UtcNow,
                    CancellationToken.None).ConfigureAwait(false);
            }

            recorded = true;
        }
        catch {
            // Keep the row for another dequeue rather than losing the poison message.
        }

        if(recorded) {
            await client.DeleteMessageAsync(message.MessageId, message.PopReceipt, cancellationToken).ConfigureAwait(false);

            return;
        }

        // Never delete an unrecorded poison. Extend visibility so the message survives and the
        // dead-letter write can be retried.
        await UpdateVisibilityAsync(client, message, cancellationToken).ConfigureAwait(false);
    }

    private async Task UpdateVisibilityAsync(QueueClient client, QueueMessage message, CancellationToken cancellationToken) {
        try {
            await client.UpdateMessageAsync(
                message.MessageId,
                message.PopReceipt,
                (BinaryData?)null,
                _options.RetryDelay,
                cancellationToken).ConfigureAwait(false);
        }
        catch {
            // Visibility expiry redelivers; at-least-once remains.
        }
    }

    private static string QueueName(string prefix, int index) {
        var suffix = $"-{index}";
        var safePrefix = SanitizeQueuePrefix(prefix);
        var maxPrefixLength = 63 - suffix.Length;

        if(safePrefix.Length > maxPrefixLength) {
            safePrefix = safePrefix.Substring(0, maxPrefixLength).TrimEnd('-');
        }

        if(safePrefix.Length < 3) {
            safePrefix = "cqrs";
        }

        return safePrefix + suffix;
    }

    private static string SanitizeQueuePrefix(string prefix) {
        var builder = new StringBuilder(prefix.Length);
        char? previous = null;

        foreach(var character in prefix.ToLowerInvariant()) {
            var next = (character is >= 'a' and <= 'z') || (character is >= '0' and <= '9')
                ? character
                : '-';
            if(next == '-' && previous == '-') {
                continue;
            }

            builder.Append(next);
            previous = next;
        }

        return builder.ToString().Trim('-');
    }

    private void EnsureStarted() {
        lock(_sync) {
            if(!_started || _stopping) {
                throw new InvalidOperationException("The Azure Storage Queues transport is not started. Call StartAsync before sending or publishing.");
            }
        }
    }

    private static AzureStorageQueuesTransportOptions Validate(AzureStorageQueuesTransportOptions options) {
        if(StringCompat.IsNullOrWhiteSpace(options.ConnectionString)) {
            throw new ArgumentException("An Azure Storage connection string is required.", nameof(options));
        }

        if(options.PollInterval <= TimeSpan.Zero ||
           options.VisibilityTimeout <= TimeSpan.Zero ||
           options.RetryDelay < TimeSpan.Zero) {
            throw new ArgumentOutOfRangeException(nameof(options), "Poll and visibility timeouts must be greater than zero; retry delay must not be negative.");
        }

        if(options.VisibilityTimeout > TimeSpan.FromDays(7)) {
            throw new ArgumentOutOfRangeException(nameof(options), "Azure Storage visibility timeout cannot exceed seven days.");
        }

        if(options.MaxDeliveryCount < 1 || options.MaxMessageBytes < 1 || options.MaxMessageBytes > 48 * 1024) {
            throw new ArgumentOutOfRangeException(nameof(options), "MaxDeliveryCount must be at least 1 and MaxMessageBytes must be between 1 and 49152.");
        }

        return options;
    }
}
