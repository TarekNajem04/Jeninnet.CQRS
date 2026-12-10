//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//
namespace Jeninnet.CQRS.Transport.Kafka;

/// <summary>
/// Kafka <see cref="IMessageTransport"/>: topic-per-message-type, keyed partitioning, consumer
/// groups with manual offset commit after the handler succeeds, and at-least-once redelivery when
/// an offset is not committed.
/// </summary>
/// <remarks>
/// <para>
/// Send and publish both produce to the message type's topic; the envelope's delivery-mode header
/// distinguishes them. With multiple handlers each handler gets its own consumer group, so publish
/// fans out and send is handled by the first group only (the others commit without invoking their
/// handler). A single consumer per group processes messages sequentially, preserving per-key
/// ordering across the topic's partitions.
/// </para>
/// <para>
/// Offsets are committed only after the handler returns successfully. A failed handler seeks back
/// to the same offset and retries after <see cref="KafkaTransportOptions.HandlerFailureDelay"/>;
/// the offset stays uncommitted, so a restart redelivers it. This is at-least-once, not Kafka
/// transactions/exactly-once.
/// </para>
/// </remarks>
public sealed class KafkaTransport : IMessageTransport, IAsyncDisposable, IDisposable {
    private const string MessageIdHeader = "x-message-id";
    private const string CorrelationHeader = "x-correlation-id";
    private const string CausationHeader = "x-causation-id";
    private const string TenantHeader = "x-tenant-id";
    private const string PartitionKeyHeader = "x-partition-key";
    private const string DeliveryModeHeader = "x-cqrs-delivery-mode";

    private readonly KafkaTransportOptions _options;
    private readonly IMessageTransportHandler[] _handlers;
    private readonly TransportNamingConvention _namingConvention;
    private readonly ReceiveFilterPipeline? _receivePipeline;
    private readonly MessageObserverInvoker? _observers;
    private readonly Lock _sync = new();
    private readonly TransportEnvelopeBuilder _envelopes;

    private IProducer<string, byte[]>? _producer;
    private IConsumer<string, byte[]>[] _consumers = [];
    private Task[] _loops = [];
    private CancellationTokenSource? _lifetime;
    private volatile bool _started;
    private volatile bool _stopping;
    private bool _disposed;

    /// <summary>Initializes the transport from options and the registered consumer handlers.</summary>
    /// <param name="options">Producer, consumer-group, topic, and partitioning options.</param>
    /// <param name="serializer">The payload serializer used to build envelopes.</param>
    /// <param name="handlers">Consumer handlers; each gets its own consumer group.</param>
    /// <param name="namingConvention">Resolves topic names.</param>
    /// <param name="receivePipeline">Applies endpoint filters, retry, and consumption timeout; <see langword="null"/> invokes handlers directly.</param>
    /// <param name="observers">Send, publish, and consume observers; <see langword="null"/> when observation is not configured.</param>
    public KafkaTransport(
        IOptions<KafkaTransportOptions> options,
        IMessageSerializer serializer,
        IEnumerable<IMessageTransportHandler> handlers,
        TransportNamingConvention namingConvention,
        ReceiveFilterPipeline? receivePipeline = null,
        MessageObserverInvoker? observers = null) {
        _options = Validate((options ?? throw new ArgumentNullException(nameof(options))).Value);
        var payloadSerializer = serializer ?? throw new ArgumentNullException(nameof(serializer));
        _handlers = handlers?.ToArray() ?? [];
        _namingConvention = namingConvention ?? throw new ArgumentNullException(nameof(namingConvention));
        _receivePipeline = receivePipeline;
        _observers = observers;
        _envelopes = TransportEnvelopeBuilders.ForBroker(payloadSerializer, _namingConvention.Describe);
    }

    /// <inheritdoc />
    public async Task StartAsync(CancellationToken cancellationToken = default) {
        CancellationTokenSource lifetime;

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

        IProducer<string, byte[]>? producer = null;
        var consumers = new List<IConsumer<string, byte[]>>();
        var loops = new List<Task>();

        try {
            var topics = ResolveTopics();

            if(_options.EnsureTopics && topics.Count > 0) {
                await EnsureTopicsAsync(topics, cancellationToken).ConfigureAwait(false);
            }

            producer = new ProducerBuilder<string, byte[]>(CreateProducerConfig()).Build();
            StartConsumers(topics, consumers, loops, lifetime.Token);

            lock(_sync) {
                if(_stopping) {
                    throw new OperationCanceledException("The Kafka transport stopped while connecting.");
                }

                _producer = producer;
                _consumers = [.. consumers];
                _loops = [.. loops];
            }
        }
        catch {
            CleanupFailedStart(producer, consumers);

            lock(_sync) {
                _started = false;
                _stopping = true;
                _lifetime?.Dispose();
                _lifetime = null;
            }

            throw;
        }
    }

    private void StartConsumers(
        List<string> topics,
        List<IConsumer<string, byte[]>> consumers,
        List<Task> loops,
        CancellationToken cancellationToken) {
        if(_handlers.Length == 0 || topics.Count == 0) {
            return;
        }

        var batchOptions = ValidateBatchHandlerOptions();

        for(var index = 0; index < _handlers.Length; index++) {
            var consumer = new ConsumerBuilder<string, byte[]>(CreateConsumerConfig(index)).Build();
            consumer.Subscribe(topics);
            consumers.Add(consumer);

            var handler = _handlers[index];
            var handlerIndex = index;

            if(handler is IMessageBatchTransportHandler batchHandler) {
                loops.Add(Task.Run(
                    () => ConsumeBatchLoopAsync(consumer, handlerIndex, batchHandler, batchOptions[handlerIndex]!, cancellationToken),
                    CancellationToken.None));
            } else {
                loops.Add(Task.Run(() => ConsumeLoopAsync(consumer, handlerIndex, handler, cancellationToken), CancellationToken.None));
            }
        }
    }

    private static void CleanupFailedStart(IProducer<string, byte[]>? producer, List<IConsumer<string, byte[]>> consumers) {
        producer?.Dispose();

        foreach(var consumer in consumers) {
            try {
                consumer.Close();
            }
            catch {
                // Best effort on a failed start.
            }

            consumer.Dispose();
        }
    }

    /// <inheritdoc />
    public async Task StopAsync(CancellationToken cancellationToken = default) {
        CancellationTokenSource? lifetime;
        IProducer<string, byte[]>? producer;
        IConsumer<string, byte[]>[] consumers;
        Task[] loops;

        lock(_sync) {
            _stopping = true;
            _started = false;
            lifetime = _lifetime;
            producer = _producer;
            consumers = _consumers;
            loops = _loops;
            _lifetime = null;
            _producer = null;
            _consumers = [];
            _loops = [];
        }

        lifetime?.Cancel(); // NOSONAR: The synchronous API is intentional for netstandard2.0/net462 compatibility.

        try {
            if(loops.Length > 0) {
                try {
                    await Task.WhenAll(loops).WaitAsync(TimeSpan.FromSeconds(10), cancellationToken).ConfigureAwait(false);
                }
                catch {
                    // Shutdown is best effort; disposing the consumers below unblocks the loops.
                }
            }
        }
        finally {
            foreach(var consumer in consumers) {
                try {
                    consumer.Close();
                }
                catch {
                    // Closing a dead consumer is best-effort.
                }

                consumer.Dispose();
            }

            producer?.Dispose();
            lifetime?.Dispose();
        }
    }

    /// <inheritdoc />
    public Task SendAsync(object message, Type messageType, TransportMessageOptions? options = null, CancellationToken cancellationToken = default) =>
        ProduceAsync(message, messageType, options, TransportDeliveryMode.Send, cancellationToken);

    /// <inheritdoc />
    public Task PublishAsync(object message, Type messageType, TransportMessageOptions? options = null, CancellationToken cancellationToken = default) =>
        ProduceAsync(message, messageType, options, TransportDeliveryMode.Publish, cancellationToken);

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

    private async Task ProduceAsync(object message, Type messageType, TransportMessageOptions? options, TransportDeliveryMode deliveryMode, CancellationToken cancellationToken) {
        Guard.NotNull(message);
        Guard.NotNull(messageType);

        var producer = GetProducer();
        var envelope = CreateEnvelope(message, messageType, options, deliveryMode);
        var isSend = deliveryMode is TransportDeliveryMode.Send;
        var record = new Message<string, byte[]> {
            Key = envelope.PartitionKey ?? envelope.MessageId,
            Value = envelope.Payload.ToArray(),
            Headers = CreateHeaders(envelope),
            Timestamp = new Timestamp(envelope.Timestamp.UtcDateTime),
        };

        if(isSend) {
            await TransportOperation.SendAsync(
                _observers,
                message,
                messageType,
                envelope,
                ct => producer.ProduceAsync(ResolveTopic(messageType), record, ct),
                cancellationToken).ConfigureAwait(false);
        } else {
            await TransportOperation.PublishAsync(
                _observers,
                message,
                messageType,
                envelope,
                ct => producer.ProduceAsync(ResolveTopic(messageType), record, ct),
                cancellationToken).ConfigureAwait(false);
        }
    }

    private async Task ConsumeLoopAsync(IConsumer<string, byte[]> consumer, int handlerIndex, IMessageTransportHandler handler, CancellationToken cancellationToken) { // NOSONAR: Complexity is inherent to this state machine/pipeline and is covered by tests.
        var handlerAttempts = new Dictionary<TopicPartitionOffset, int>();

        try {
            while(!cancellationToken.IsCancellationRequested) {
                ConsumeResult<string, byte[]>? result;

                try {
                    result = consumer.Consume(cancellationToken);
                }
                catch(OperationCanceledException) {
                    return;
                }
                catch(ConsumeException) {
                    await DelayAsync(cancellationToken).ConfigureAwait(false);

                    continue;
                }
                catch(KafkaException) {
                    await DelayAsync(cancellationToken).ConfigureAwait(false);

                    continue;
                }

                if(result?.IsPartitionEOF != false) {
                    continue;
                }

                var envelope = CreateIncomingEnvelope(result);

                if(envelope.DeliveryMode is TransportDeliveryMode.Send && handlerIndex is not 0) {
                    // Send is point-to-point; every group consumes the record, only the first handles it.
                    await CommitAsync(consumer, result, cancellationToken).ConfigureAwait(false);

                    continue;
                }

                try {
                    if(_receivePipeline is null) {
                        await handler.HandleAsync(envelope, cancellationToken).ConfigureAwait(false);
                    } else {
                        await _receivePipeline.HandleAsync(handler, envelope, cancellationToken).ConfigureAwait(false);
                    }
                }
                catch(OperationCanceledException) when(cancellationToken.IsCancellationRequested) {
                    return;
                }
                catch(Exception exception) {
                    var attempt = handlerAttempts.TryGetValue(result.TopicPartitionOffset, out var previous)
                        ? previous + 1
                        : 1;

                    // Bound poison retries: after the cap the record is produced to the dead-letter
                    // topic and its offset is committed, so one bad record cannot block the partition.
                    if(attempt >= _options.MaxHandlerAttempts) {
                        handlerAttempts.Remove(result.TopicPartitionOffset);

                        if(await TryDeadLetterAsync(result, exception, cancellationToken).ConfigureAwait(false)) {
                            await CommitAsync(consumer, result, cancellationToken).ConfigureAwait(false);

                            continue;
                        }

                        // The dead-letter produce failed; keep the offset uncommitted and retry.
                    } else {
                        handlerAttempts[result.TopicPartitionOffset] = attempt;
                    }

                    // Keep the offset uncommitted and replay the same record. A restart also
                    // redelivers it because the group's committed offset stays behind.
                    try {
                        consumer.Seek(result.TopicPartitionOffset);
                    }
                    catch(KafkaException) {
                        return;
                    }

                    await DelayAsync(cancellationToken).ConfigureAwait(false);

                    continue;
                }

                handlerAttempts.Remove(result.TopicPartitionOffset);
                await CommitAsync(consumer, result, cancellationToken).ConfigureAwait(false);
            }
        }
        finally {
            try {
                consumer.Close();
            }
            catch {
                // Closing a dead consumer is best-effort.
            }
        }
    }

    private static async Task<(List<BatchRecord> Records, bool ConsumeFailed)?> CollectBatchAsync(
        IConsumer<string, byte[]> consumer,
        ConsumeResult<string, byte[]> first,
        int handlerIndex,
        BatchReceiveOptions options,
        CancellationToken cancellationToken) {
        var records = new List<BatchRecord>(options.MaxBatchSize) {
            CreateBatchRecord(first, handlerIndex),
        };
        var deadline = DateTimeOffset.UtcNow + options.BatchTimeout;
        var consumeFailed = false;

        while(records.Count < options.MaxBatchSize && !cancellationToken.IsCancellationRequested) {
            var remaining = deadline - DateTimeOffset.UtcNow;

            if(remaining <= TimeSpan.Zero) {
                break;
            }

            ConsumeResult<string, byte[]>? next;

            try {
                next = consumer.Consume(remaining);
            }
            catch(OperationCanceledException) {
                return null;
            }
            catch(ConsumeException) {
                consumeFailed = true;

                break;
            }
            catch(KafkaException) {
                consumeFailed = true;

                break;
            }

            if(next is null) {
                break;
            }

            if(next.IsPartitionEOF) {
                continue;
            }

            records.Add(CreateBatchRecord(next, handlerIndex));
        }

        return (records, consumeFailed);
    }

    private async Task<bool> HandleOutcomeAsync(
        BatchApplyOutcome outcome,
        List<BatchRecord> records,
        bool consumeFailed,
        Dictionary<TopicPartitionOffset, int> batchAttempts,
        IConsumer<string, byte[]> consumer,
        CancellationToken cancellationToken) {
        if(outcome is BatchApplyOutcome.Stop) {
            return true;
        }

        if(outcome is BatchApplyOutcome.Retry) {
            var key = records[0].Result.TopicPartitionOffset;
            var attempt = batchAttempts.TryGetValue(key, out var previous) ? previous + 1 : 1;

            // Bound batch poison: after the cap, dead-letter the failed records and commit past
            // them so one bad batch cannot block the partition forever.
            if(attempt >= _options.MaxHandlerAttempts) {
                batchAttempts.Remove(key);

                if(await TryDeadLetterBatchAsync(records, cancellationToken).ConfigureAwait(false)) {
                    await CommitBatchOffsetsAsync(consumer, records, cancellationToken).ConfigureAwait(false);

                    return false;
                }
            } else {
                batchAttempts[key] = attempt;
            }

            // The collected records are already owned by this consumer; deliver them and pace the
            // next poll instead of hot-looping on a poison batch.
            await DelayAsync(cancellationToken).ConfigureAwait(false);
        } else if(consumeFailed) {
            await DelayAsync(cancellationToken).ConfigureAwait(false);
        }

        return false;
    }

    private async Task ConsumeBatchLoopAsync(
        IConsumer<string, byte[]> consumer,
        int handlerIndex,
        IMessageBatchTransportHandler handler,
        BatchReceiveOptions options,
        CancellationToken cancellationToken) {
        var batchAttempts = new Dictionary<TopicPartitionOffset, int>();

        try {
            while(!cancellationToken.IsCancellationRequested) {
                ConsumeResult<string, byte[]>? first;

                try {
                    first = consumer.Consume(cancellationToken);
                }
                catch(OperationCanceledException) {
                    return;
                }
                catch(ConsumeException) {
                    await DelayAsync(cancellationToken).ConfigureAwait(false);

                    continue;
                }
                catch(KafkaException) {
                    await DelayAsync(cancellationToken).ConfigureAwait(false);

                    continue;
                }

                if(first?.IsPartitionEOF != false) {
                    continue;
                }

                var collected = await CollectBatchAsync(consumer, first, handlerIndex, options, cancellationToken).ConfigureAwait(false);
                if(collected is not { } batch) {
                    return;
                }

                var outcome = await ApplyBatchAsync(consumer, handler, batch.Records, cancellationToken).ConfigureAwait(false);
                if(await HandleOutcomeAsync(outcome, batch.Records, batch.ConsumeFailed, batchAttempts, consumer, cancellationToken).ConfigureAwait(false)) {
                    return;
                }
            }
        }
        finally {
            try {
                consumer.Close();
            }
            catch {
                // Closing a dead consumer is best-effort.
            }
        }
    }

    private static async Task<BatchApplyOutcome> ApplyBatchAsync(
        IConsumer<string, byte[]> consumer,
        IMessageBatchTransportHandler handler,
        List<BatchRecord> records,
        CancellationToken cancellationToken) {
        var handled = records.Where(static record => record.Handled).ToList();

        if(handled.Count == 0) {
            return await CommitBatchProgressAsync(consumer, records, cancellationToken).ConfigureAwait(false)
                ? BatchApplyOutcome.Continue
                : BatchApplyOutcome.Stop;
        }

        var (result, terminal) = await InvokeBatchAsync(consumer, handler, handled, records, cancellationToken).ConfigureAwait(false);
        if(terminal is { } outcome) {
            return outcome;
        }

        for(var index = 0; index < handled.Count; index++) {
            handled[index].Succeeded = result!.Items[index].Succeeded;
        }

        if(!await CommitBatchProgressAsync(consumer, records, cancellationToken).ConfigureAwait(false)) {
            return BatchApplyOutcome.Stop;
        }

        return result!.FirstFailedIndex is null ? BatchApplyOutcome.Continue : BatchApplyOutcome.Retry;
    }

    private static async Task<(TransportBatchResult? Result, BatchApplyOutcome? Terminal)> InvokeBatchAsync(
        IConsumer<string, byte[]> consumer,
        IMessageBatchTransportHandler handler,
        List<BatchRecord> handled,
        List<BatchRecord> records,
        CancellationToken cancellationToken) {
        try {
            var envelopes = handled.Select(static record => record.Envelope).ToArray();
            var result = await handler
                .HandleBatchAsync(new TransportBatch(envelopes), cancellationToken)
                .ConfigureAwait(false)
                ?? throw new InvalidOperationException(
                    $"Kafka batch consumer '{handler.GetType().Name}' returned a null result.");

            if(result.Items.Count != handled.Count) {
                throw new InvalidOperationException(
                    $"Kafka batch consumer '{handler.GetType().Name}' returned {result.Items.Count} results for {handled.Count} envelopes.");
            }

            return (result, null);
        }
        catch(OperationCanceledException) when(cancellationToken.IsCancellationRequested) {
            return (null, BatchApplyOutcome.Stop);
        }
        catch {
            // A whole-batch failure has no per-item outcome: rewind every touched partition so no
            // accepted offset is acknowledged without its handler decision.
            return (null, RewindBatch(consumer, records) ? BatchApplyOutcome.Retry : BatchApplyOutcome.Stop);
        }
    }

    private static async Task<bool> CommitBatchProgressAsync(
        IConsumer<string, byte[]> consumer,
        List<BatchRecord> records,
        CancellationToken cancellationToken) {
        foreach(var partition in records.GroupBy(static record => record.Result.TopicPartition)) {
            if(!await CommitPartitionAsync(consumer, partition, cancellationToken).ConfigureAwait(false)) {
                return false;
            }
        }

        return true;
    }

    private static async Task<bool> CommitPartitionAsync(
        IConsumer<string, byte[]> consumer,
        IEnumerable<BatchRecord> partition,
        CancellationToken cancellationToken) {
        BatchRecord? lastSuccess = null;
        BatchRecord? firstFailure = null;

        foreach(var record in partition) {
            if(record.Succeeded) {
                if(firstFailure is null) {
                    lastSuccess = record;
                }
            } else {
                firstFailure ??= record;
            }
        }

        // Kafka commits a cumulative offset, so only the contiguous successful prefix can be
        // acknowledged. A failed item and everything after it in that partition replay.
        if(lastSuccess is not null) {
            await CommitAsync(consumer, lastSuccess.Result, cancellationToken).ConfigureAwait(false);
        }

        if(firstFailure is not null) {
            try {
                consumer.Seek(firstFailure.Result.TopicPartitionOffset);
            }
            catch(KafkaException) {
                return false;
            }
        }

        return true;
    }

    private static bool RewindBatch(IConsumer<string, byte[]> consumer, List<BatchRecord> records) {
        foreach(var partition in records.GroupBy(static record => record.Result.TopicPartition)) {
            try {
                consumer.Seek(partition.First().Result.TopicPartitionOffset);
            }
            catch(KafkaException) {
                return false;
            }
        }

        return true;
    }

    private async Task<bool> TryDeadLetterBatchAsync(
        List<BatchRecord> records,
        CancellationToken cancellationToken) {
        foreach(var record in records) {
            if(record.Succeeded) {
                continue;
            }

            if(!await TryDeadLetterAsync(record.Result, "BatchHandlerFailure", cancellationToken).ConfigureAwait(false)) {
                return false;
            }
        }

        return true;
    }

    private static async Task CommitBatchOffsetsAsync(
        IConsumer<string, byte[]> consumer,
        List<BatchRecord> records,
        CancellationToken cancellationToken) {
        // Kafka commits a cumulative offset: committing the highest offset per partition
        // acknowledges every record in the dead-lettered batch.
        foreach(var partition in records.GroupBy(static record => record.Result.TopicPartition)) {
            var last = partition.OrderBy(static record => record.Result.Offset.Value).Last();
            await CommitAsync(consumer, last.Result, cancellationToken).ConfigureAwait(false);
        }
    }

    private static BatchRecord CreateBatchRecord(ConsumeResult<string, byte[]> result, int handlerIndex) {
        var envelope = CreateIncomingEnvelope(result);
        var handled = envelope.DeliveryMode is not TransportDeliveryMode.Send || handlerIndex is 0;

        return new BatchRecord(result, envelope, handled);
    }

    private BatchReceiveOptions?[] ValidateBatchHandlerOptions() {
        var options = new BatchReceiveOptions?[_handlers.Length];

        for(var index = 0; index < _handlers.Length; index++) {
            if(_handlers[index] is not IMessageBatchTransportHandler handler) {
                continue;
            }

            var batch = handler.BatchOptions
                ?? throw new InvalidOperationException(
                    $"Kafka batch consumer '{handler.GetType().Name}' must expose BatchOptions.");

            batch.Validate(handler.GetType().Name);
            options[index] = batch;
        }

        return options;
    }

    private static async Task CommitAsync(IConsumer<string, byte[]> consumer, ConsumeResult<string, byte[]> result, CancellationToken cancellationToken) {
        while(!cancellationToken.IsCancellationRequested) {
            try {
                consumer.Commit(result);

                return;
            }
            catch(KafkaException) {
                // A commit failure must not advance the loop: retry until it succeeds or the
                // transport stops, otherwise a later commit could skip the failed record.
                await Task.Delay(500, cancellationToken).ConfigureAwait(false);
            }
        }
    }

    private async Task DelayAsync(CancellationToken cancellationToken) {
        try {
            await Task.Delay(_options.HandlerFailureDelay, cancellationToken).ConfigureAwait(false);
        }
        catch(OperationCanceledException) {
            // The loop observes cancellation on its next iteration.
        }
    }

    private async Task EnsureTopicsAsync(IReadOnlyList<string> topics, CancellationToken cancellationToken) {
        using var admin = new AdminClientBuilder(new AdminClientConfig {
            BootstrapServers = _options.BootstrapServers,
            ClientId = _options.ClientId,
        }).Build();

        var specifications = topics
            .Select(topic => new TopicSpecification {
                Name = topic,
                NumPartitions = _options.NumPartitions,
                ReplicationFactor = _options.ReplicationFactor,
            })
            .ToList();

        try {
            await admin.CreateTopicsAsync(specifications).WaitAsync(cancellationToken).ConfigureAwait(false);
        }
        catch(CreateTopicsException exception) when(!exception.Results.Any(static result => result.Error.Code is not ErrorCode.TopicAlreadyExists)) {
            // Every topic already exists; keep the exception for the filter's intent.
            _ = exception;
        }
    }

    private List<string> ResolveTopics() {
        var topics = new List<string>(_options.Subscriptions.Count);
        var seen = new HashSet<string>(StringComparer.Ordinal);

        foreach(var subscription in _options.Subscriptions) {
            var topic = StringCompat.IsNullOrWhiteSpace(subscription.Topic)
                ? _namingConvention.Describe(subscription.MessageType).Topic
                : subscription.Topic;

            if(seen.Add(topic)) {
                topics.Add(topic);
            }
        }

        return topics;
    }

    private string ResolveTopic(Type messageType) {
        foreach(var subscription in _options.Subscriptions) {
            if(subscription.MessageType == messageType && !StringCompat.IsNullOrWhiteSpace(subscription.Topic)) {
                return subscription.Topic;
            }
        }

        return _namingConvention.Describe(messageType).Topic;
    }

    private ProducerConfig CreateProducerConfig() => new() {
        BootstrapServers = _options.BootstrapServers,
        ClientId = _options.ClientId,
        EnableIdempotence = _options.EnableIdempotence,
        Acks = Acks.All,
    };

    private Task<bool> TryDeadLetterAsync(
        ConsumeResult<string, byte[]> result,
        Exception exception,
        CancellationToken cancellationToken) =>
        TryDeadLetterAsync(result, exception.GetType().Name, cancellationToken);

    private async Task<bool> TryDeadLetterAsync(
        ConsumeResult<string, byte[]> result,
        string reason,
        CancellationToken cancellationToken) {
        var producer = _producer;

        if(producer is null) {
            return false;
        }

        var headers = new Headers();

        if(result.Message.Headers is not null) {
            foreach(var header in result.Message.Headers) {
                headers.Add(header);
            }
        }

        headers.Add("x-cqrs-dead-letter-reason", Encoding.UTF8.GetBytes(reason));

        try {
            await producer.ProduceAsync(
                result.Topic + _options.DeadLetterTopicSuffix,
                new Message<string, byte[]> {
                    Key = result.Message.Key,
                    Value = result.Message.Value,
                    Headers = headers,
                },
                cancellationToken).ConfigureAwait(false);

            return true;
        }
        catch(KafkaException) {
            return false;
        }
    }

    private ConsumerConfig CreateConsumerConfig(int handlerIndex) => new() {
        BootstrapServers = _options.BootstrapServers,
        ClientId = _options.ClientId,
        // Stable per handler index: adding or removing a handler must not change an existing
        // group's id, which would replay the whole topic from the earliest offset.
        GroupId = $"{_options.ConsumerGroup}.{handlerIndex}",
        EnableAutoCommit = false,
        EnableAutoOffsetStore = false,
        AutoOffsetReset = AutoOffsetReset.Earliest,
        AllowAutoCreateTopics = true,
    };

    private TransportEnvelope CreateEnvelope(object message, Type messageType, TransportMessageOptions? options, TransportDeliveryMode deliveryMode) =>
        _envelopes.Create(message, messageType, options, deliveryMode);

    private static Headers CreateHeaders(TransportEnvelope envelope) {
        var headers = new Headers();

        foreach(var pair in envelope.Headers) {
            headers.Add(pair.Key, Encoding.UTF8.GetBytes(pair.Value));
        }

        return headers;
    }

    private static TransportEnvelope CreateIncomingEnvelope(ConsumeResult<string, byte[]> result) {
        var headers = ConvertHeaders(result.Message.Headers);
        var messageType = TransportHeaders.GetMessageType(headers) ?? string.Empty;
        var deliveryMode = headers.TryGetValue(DeliveryModeHeader, out var mode) && string.Equals(mode, "send", StringComparison.Ordinal)
            ? TransportDeliveryMode.Send
            : TransportDeliveryMode.Publish;
        var partitionKey = result.Message.Key ?? (headers.TryGetValue(PartitionKeyHeader, out var key) ? key : null);
        var timestamp = result.Message.Timestamp.Type is TimestampType.NotAvailable
            ? DateTimeOffset.UtcNow
            : new DateTimeOffset(result.Message.Timestamp.UtcDateTime);
        var topology = new TransportTopology(result.Topic, result.Topic, result.Topic, result.Message.Key ?? string.Empty);

        return new TransportEnvelope(
            headers.TryGetValue(MessageIdHeader, out var messageId) && !StringCompat.IsNullOrWhiteSpace(messageId) ? messageId : Guid.NewGuid().ToString("N"),
            messageType,
            TransportHeaders.GetContentType(headers) ?? string.Empty,
            result.Message.Value ?? [],
            headers.TryGetValue(CorrelationHeader, out var correlationId) ? correlationId : null,
            headers.TryGetValue(CausationHeader, out var causationId) ? causationId : null,
            headers.TryGetValue(TenantHeader, out var tenantId) ? tenantId : null,
            partitionKey,
            timestamp,
            headers,
            topology,
            deliveryMode) {
            MessageVersion = TransportHeaders.GetMessageVersion(headers),
        };
    }

    private static Dictionary<string, string> ConvertHeaders(Headers? headers) {
        var converted = new Dictionary<string, string>(StringComparer.Ordinal);

        if(headers is null) {
            return converted;
        }

        foreach(var header in headers) {
            var bytes = header.GetValueBytes();
            converted[header.Key] = bytes is null ? string.Empty : Encoding.UTF8.GetString(bytes);
        }

        return converted;
    }

    private IProducer<string, byte[]> GetProducer() {
        if(!_started || _stopping) {
            throw new InvalidOperationException("The Kafka transport is not started. Call StartAsync before publishing.");
        }

        return _producer ?? throw new InvalidOperationException("The Kafka transport producer is not available.");
    }

    private enum BatchApplyOutcome {
        Continue,
        Retry,
        Stop,
    }

    private sealed class BatchRecord(ConsumeResult<string, byte[]> result, TransportEnvelope envelope, bool handled) {
        public ConsumeResult<string, byte[]> Result { get; } = result;

        public TransportEnvelope Envelope { get; } = envelope;

        public bool Handled { get; } = handled;

        public bool Succeeded { get; set; } = !handled;
    }

    private static KafkaTransportOptions Validate(KafkaTransportOptions options) {
        Guard.NotNull(options);

        if(StringCompat.IsNullOrWhiteSpace(options.BootstrapServers)) {
            throw new ArgumentException("BootstrapServers must not be empty.", nameof(options));
        }

        if(StringCompat.IsNullOrWhiteSpace(options.ConsumerGroup)) {
            throw new ArgumentException("ConsumerGroup must not be empty.", nameof(options));
        }

        if(options.NumPartitions is <= 0) {
            throw new ArgumentOutOfRangeException(nameof(options), options.NumPartitions, "NumPartitions must be greater than zero.");
        }

        if(options.ReplicationFactor is <= 0) {
            throw new ArgumentOutOfRangeException(nameof(options), options.ReplicationFactor, "ReplicationFactor must be greater than zero.");
        }

        if(options.HandlerFailureDelay < TimeSpan.Zero) {
            throw new ArgumentOutOfRangeException(nameof(options), options.HandlerFailureDelay, "HandlerFailureDelay must not be negative.");
        }

        if(options.MaxHandlerAttempts < 1) {
            throw new ArgumentOutOfRangeException(nameof(options), options.MaxHandlerAttempts, "MaxHandlerAttempts must be at least 1.");
        }

        if(StringCompat.IsNullOrWhiteSpace(options.DeadLetterTopicSuffix)) {
            throw new ArgumentException("DeadLetterTopicSuffix must not be empty.", nameof(options));
        }

        foreach(var subscription in options.Subscriptions) { // NOSONAR: Explicit loop is clearer and faster than a LINQ pipeline here.
            if(subscription.MessageType is null || subscription.MessageType == typeof(object)) {
                throw new ArgumentException("Every Kafka subscription must set a concrete MessageType.", nameof(options));
            }
        }

        return options;
    }
}
