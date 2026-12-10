//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//
namespace Jeninnet.CQRS.Transport.Nats;

/// <summary>
/// NATS JetStream <see cref="IMessageTransport"/>: durable streams, one durable pull consumer per
/// handler, explicit acks, delayed naks for redelivery, and an explicit dead-letter subject.
/// </summary>
/// <remarks>
/// Delivery is at-least-once. A handler failure naks the message with a delay; after
/// <see cref="NatsTransportOptions.MaxDeliveryAttempts"/> the original payload is published to the
/// dead-letter subject and the delivery is terminated. A crash leaves the message unacknowledged,
/// so JetStream redelivers it after <see cref="NatsTransportOptions.AckWait"/>. Send and publish
/// both write to the message type's subject; the delivery-mode header keeps send point-to-point
/// (only the first handler handles it) while publish fans out to every handler.
/// </remarks>
public sealed class NatsTransport : IMessageTransport, IAsyncDisposable, IDisposable {
    private const string DeliveryModeHeader = "x-cqrs-delivery-mode";
    private const string DeadLetterHeader = "x-cqrs-dead-letter";
    private const string DeadLetterSourceHeader = "x-cqrs-original-subject";
    private const string DeadLetterReasonHeader = "x-cqrs-dead-letter-reason";
    private const string DeliveryAttemptsHeader = "x-cqrs-delivery-attempts";

    private static readonly Action<ILogger, Exception?> _consumeLoopFailed =
        LoggerMessage.Define(LogLevel.Warning, new EventId(1, "NatsConsumeLoopFailed"), "NATS consume loop failed; retrying.");
    private static readonly Action<ILogger, string, int, Exception?> _handlerFailed =
        LoggerMessage.Define<string, int>(LogLevel.Warning, new EventId(2, "NatsHandlerFailed"), "NATS handler failed for '{MessageType}' on delivery {Attempt}; redelivery/dead-letter policy applies.");
    private static readonly Action<ILogger, string, Exception?> _deadLetterFailed =
        LoggerMessage.Define<string>(LogLevel.Error, new EventId(3, "NatsDeadLetterFailed"), "NATS dead-letter publish failed for '{Subject}'; the delivery is naked instead.");

    private readonly NatsTransportOptions _options;
    private readonly IMessageTransportHandler[] _handlers;
    private readonly TransportNamingConvention _namingConvention;
    private readonly ReceiveFilterPipeline? _receivePipeline;
    private readonly MessageObserverInvoker? _observers;
    private readonly ILogger<NatsTransport>? _logger;
    private readonly TransportEnvelopeBuilder _envelopes;
    private readonly Lock _sync = new();
    private readonly SemaphoreSlim _streamGate = new(1, 1);
    private readonly HashSet<string> _ensuredSubjects = new(StringComparer.Ordinal);

    private NatsConnection? _connection;
    private INatsJSContext? _jetStream;
    private Task[] _loops = [];
    private CancellationTokenSource? _lifetime;
    private volatile bool _started;
    private volatile bool _stopping;
    private bool _disposed;

    /// <summary>Initializes the transport from options and the registered consumer handlers.</summary>
    /// <param name="options">Connection, consumer, redelivery, and dead-letter options.</param>
    /// <param name="serializer">The payload serializer used to build envelopes.</param>
    /// <param name="handlers">Consumer handlers; each gets its own durable consumer.</param>
    /// <param name="namingConvention">Resolves subjects and stream names.</param>
    /// <param name="receivePipeline">Applies endpoint filters, retry, and consumption timeout; <see langword="null"/> invokes handlers directly.</param>
    /// <param name="observers">Send, publish, and consume observers; <see langword="null"/> when observation is not configured.</param>
    /// <param name="logger">Optional logger for retryable failures.</param>
    public NatsTransport(
        IOptions<NatsTransportOptions> options,
        IMessageSerializer serializer,
        IEnumerable<IMessageTransportHandler> handlers,
        TransportNamingConvention namingConvention,
        ReceiveFilterPipeline? receivePipeline = null,
        MessageObserverInvoker? observers = null,
        ILogger<NatsTransport>? logger = null) {
        _options = Validate((options ?? throw new ArgumentNullException(nameof(options))).Value);
        var payloadSerializer = serializer ?? throw new ArgumentNullException(nameof(serializer));
        _handlers = handlers?.ToArray() ?? [];
        _namingConvention = namingConvention ?? throw new ArgumentNullException(nameof(namingConvention));
        _receivePipeline = receivePipeline;
        _observers = observers;
        _logger = logger;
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

        NatsConnection? connection = null;

        try {
            connection = new NatsConnection(CreateNatsOptions());
            await connection.ConnectAsync().ConfigureAwait(false);

            var jetStream = new NatsJSContext(connection);
            var subscriptions = ResolveSubscriptions();

            lock(_sync) {
                if(_stopping) {
                    throw new OperationCanceledException("The NATS transport stopped while connecting.");
                }

                _connection = connection;
                _jetStream = jetStream;
            }

            foreach(var subscription in subscriptions) {
                await EnsureStreamAsync(jetStream, subscription.Subject!, cancellationToken).ConfigureAwait(false);
            }

            var loops = new List<Task>();

            if(_handlers.Length > 0 && subscriptions.Count > 0) {
                foreach(var subscription in subscriptions) {
                    for(var handlerIndex = 0; handlerIndex < _handlers.Length; handlerIndex++) {
                        var consumer = await jetStream.CreateOrUpdateConsumerAsync(
                            NatsTransportTopology.StreamName(subscription.Subject!),
                            CreateConsumerConfig(subscription.Subject!, subscription.MessageType, handlerIndex),
                            cancellationToken).ConfigureAwait(false);

                        var handler = _handlers[handlerIndex];
                        var index = handlerIndex;
                        loops.Add(Task.Run(
                            () => ConsumeLoopAsync(jetStream, consumer, index, handler, lifetime.Token),
                            CancellationToken.None));
                    }
                }
            }

            lock(_sync) {
                if(_stopping) {
                    throw new OperationCanceledException("The NATS transport stopped while starting consumers.");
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
                _connection = null;
                _jetStream = null;
            }

            if(connection is not null) {
                await connection.DisposeAsync().ConfigureAwait(false);
            }

            throw;
        }
    }

    /// <inheritdoc />
    public async Task StopAsync(CancellationToken cancellationToken = default) {
        CancellationTokenSource? lifetime;
        NatsConnection? connection;
        Task[] loops;

        lock(_sync) {
            _stopping = true;
            _started = false;
            lifetime = _lifetime;
            connection = _connection;
            loops = _loops;
            _lifetime = null;
            _connection = null;
            _jetStream = null;
            _loops = [];
        }

        lifetime?.Cancel(); // NOSONAR: The synchronous API is intentional for netstandard2.0 compatibility.

        try {
            if(loops.Length > 0) {
                try {
                    await Task.WhenAll(loops).WaitAsync(TimeSpan.FromSeconds(10), cancellationToken).ConfigureAwait(false);
                }
                catch(Exception exception) {
                    if(_logger is not null) {
                        _consumeLoopFailed(_logger, exception);
                    }
                }
            }
        }
        finally {
            if(connection is not null) {
                await connection.DisposeAsync().ConfigureAwait(false);
            }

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

        var jetStream = GetJetStream();
        var subject = ResolveSubject(messageType);
        await EnsureStreamAsync(jetStream, subject, cancellationToken).ConfigureAwait(false);

        var envelope = CreateEnvelope(message, messageType, options, deliveryMode);

        Task PublishCore(CancellationToken cancellationToken) =>
            PublishAsync(jetStream, subject, envelope, cancellationToken);

        if(deliveryMode is TransportDeliveryMode.Send) {
            await TransportOperation.SendAsync(_observers, message, messageType, envelope, PublishCore, cancellationToken).ConfigureAwait(false);
        } else {
            await TransportOperation.PublishAsync(_observers, message, messageType, envelope, PublishCore, cancellationToken).ConfigureAwait(false);
        }
    }

    private static async Task PublishAsync(INatsJSContext jetStream, string subject, TransportEnvelope envelope, CancellationToken cancellationToken) {
        var ack = await jetStream.PublishAsync(
            subject,
            envelope.Payload.ToArray(),
            opts: new NatsJSPubOpts { MsgId = envelope.MessageId },
            headers: CreateHeaders(envelope),
            cancellationToken: cancellationToken).ConfigureAwait(false);

        ack.EnsureSuccess();
    }

    private async Task ConsumeLoopAsync(
        INatsJSContext jetStream,
        INatsJSConsumer consumer,
        int handlerIndex,
        IMessageTransportHandler handler,
        CancellationToken cancellationToken) {
        while(!cancellationToken.IsCancellationRequested) {
            try {
                await ConsumeMessagesAsync(jetStream, consumer, handlerIndex, handler, cancellationToken).ConfigureAwait(false);

                return;
            }
            catch(OperationCanceledException) when(cancellationToken.IsCancellationRequested) {
                return;
            }
            catch(Exception exception) {
                if(_logger is not null) {
                    _consumeLoopFailed(_logger, exception);
                }

                try {
                    await Task.Delay(_options.RetryDelay, cancellationToken).ConfigureAwait(false);
                }
                catch(OperationCanceledException) {
                    return;
                }
            }
        }
    }

    private async Task ConsumeMessagesAsync(
        INatsJSContext jetStream,
        INatsJSConsumer consumer,
        int handlerIndex,
        IMessageTransportHandler handler,
        CancellationToken cancellationToken) {
        var options = new NatsJSConsumeOpts { MaxMsgs = _options.PrefetchCount };

        await foreach(var message in consumer.ConsumeAsync<byte[]>(opts: options, cancellationToken: cancellationToken).ConfigureAwait(false)) {
            if(cancellationToken.IsCancellationRequested) {
                return;
            }

            await ProcessMessageAsync(jetStream, message, handlerIndex, handler, cancellationToken).ConfigureAwait(false);
        }
    }

    private async Task ProcessMessageAsync(
        INatsJSContext jetStream,
        INatsJSMsg<byte[]> message,
        int handlerIndex,
        IMessageTransportHandler handler,
        CancellationToken cancellationToken) {
        var envelope = CreateIncomingEnvelope(message);

        if(envelope.DeliveryMode is TransportDeliveryMode.Send && handlerIndex is not 0) {
            await message.AckAsync(cancellationToken: CancellationToken.None).ConfigureAwait(false);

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
        catch(Exception error) {
            await HandleFailureAsync(jetStream, message, envelope, error).ConfigureAwait(false);

            return;
        }

        // The ack is not part of the handler transaction: a failed ack redelivers an already
        // handled message (at-least-once), never a handler failure or a dead-letter decision.
        try {
            await message.AckAsync(cancellationToken: CancellationToken.None).ConfigureAwait(false);
        }
        catch {
            // Redelivery on the broker side remains the contract.
        }
    }

    private async Task HandleFailureAsync(INatsJSContext jetStream, INatsJSMsg<byte[]> message, TransportEnvelope envelope, Exception error) {
        var delivered = message.Metadata?.NumDelivered ?? 1;
        var attempt = delivered > int.MaxValue ? int.MaxValue : (int)delivered;

        if(_logger is not null) {
            _handlerFailed(_logger, envelope.MessageType, attempt, error);
        }

        if(NatsDeliveryPolicy.Decide(attempt, _options.MaxDeliveryAttempts, _options.EnableDeadLetter) is NatsDeliveryAction.DeadLetter) {
            try {
                await PublishDeadLetterAsync(jetStream, envelope, error, attempt).ConfigureAwait(false);
                await message.AckTerminateAsync(
                    new AckOpts { TerminateReason = "max delivery attempts reached" },
                    CancellationToken.None).ConfigureAwait(false);

                return;
            }
            catch(Exception deadLetterError) {
                if(_logger is not null) {
                    _deadLetterFailed(_logger, envelope.Topology.Topic, deadLetterError);
                }
            }
        }

        await message.NakAsync(
            new AckOpts { NakDelay = _options.NakDelay },
            CancellationToken.None).ConfigureAwait(false);
    }

    private async Task PublishDeadLetterAsync(INatsJSContext jetStream, TransportEnvelope envelope, Exception error, int attempt) {
        var subject = NatsTransportTopology.DeadLetterSubject(envelope.Topology.Topic, _options.DeadLetterSubjectSuffix);
        var headers = CreateHeaders(envelope);

        headers[DeadLetterHeader] = "true";
        headers[DeadLetterSourceHeader] = envelope.Topology.Topic;
        headers[DeadLetterReasonHeader] = $"{error.GetType().Name}: {Truncate(error.Message, 1024)}";
        headers[DeliveryAttemptsHeader] = attempt.ToString(CultureInfo.InvariantCulture);

        var ack = await jetStream.PublishAsync(
            subject,
            envelope.Payload.ToArray(),
            opts: new NatsJSPubOpts { MsgId = $"{envelope.MessageId}-dlq" },
            headers: headers,
            cancellationToken: CancellationToken.None).ConfigureAwait(false);

        ack.EnsureSuccess();
    }

    private async Task EnsureStreamAsync(INatsJSContext jetStream, string subject, CancellationToken cancellationToken) {
        await _streamGate.WaitAsync(cancellationToken).ConfigureAwait(false);

        try {
            if(_ensuredSubjects.Contains(subject)) {
                return;
            }

            if(_options.CreateStreams) {
                var subjects = new List<string> { subject };

                if(_options.EnableDeadLetter) {
                    subjects.Add(NatsTransportTopology.DeadLetterSubject(subject, _options.DeadLetterSubjectSuffix));
                }

                var config = new StreamConfig(NatsTransportTopology.StreamName(subject), subjects) {
                    Storage = StreamConfigStorage.File,
                };

                await jetStream.CreateOrUpdateStreamAsync(config, cancellationToken).ConfigureAwait(false);
            }

            _ensuredSubjects.Add(subject);
        }
        finally {
            _streamGate.Release();
        }
    }

    private List<NatsSubscription> ResolveSubscriptions() {
        var resolved = new List<NatsSubscription>(_options.Subscriptions.Count);
        var seen = new HashSet<string>(StringComparer.Ordinal);

        foreach(var subscription in _options.Subscriptions) {
            var explicitSubject = subscription.Subject;
            var subject = StringCompat.IsNullOrWhiteSpace(explicitSubject)
                ? _namingConvention.Describe(subscription.MessageType).Topic
                : explicitSubject;

            if(seen.Add($"{subscription.MessageType.FullName}|{subject}")) {
                resolved.Add(new NatsSubscription {
                    MessageType = subscription.MessageType,
                    Subject = subject,
                });
            }
        }

        return resolved;
    }

    private string ResolveSubject(Type messageType) {
        foreach(var subscription in _options.Subscriptions) {
            if(subscription.MessageType == messageType && !StringCompat.IsNullOrWhiteSpace(subscription.Subject)) {
                return subscription.Subject;
            }
        }

        return _namingConvention.Describe(messageType).Topic;
    }

    private ConsumerConfig CreateConsumerConfig(string subject, Type messageType, int handlerIndex) => new(NatsTransportTopology.ConsumerName(subject, messageType, handlerIndex)) {
        AckPolicy = ConsumerConfigAckPolicy.Explicit,
        FilterSubject = subject,
        DeliverPolicy = ConsumerConfigDeliverPolicy.All,
        AckWait = _options.AckWait,
        MaxAckPending = _options.PrefetchCount,
    };

    private NatsOpts CreateNatsOptions() {
        var tls = new NatsTlsOpts {
            Mode = _options.UseTls ? TlsMode.Require : TlsMode.Auto,
            CaFile = NullIfWhiteSpace(_options.CaFile),
            CertBundleFile = NullIfWhiteSpace(_options.CertBundleFile),
            CertBundleFilePassword = NullIfWhiteSpace(_options.CertBundleFilePassword),
            InsecureSkipVerify = _options.AllowInsecureTls,
        };

        return new NatsOpts {
            Url = _options.Url,
            Name = StringCompat.IsNullOrWhiteSpace(_options.Name) ? "Jeninnet.CQRS.Transport.Nats" : _options.Name,
            AuthOpts = new NatsAuthOpts {
                Username = NullIfWhiteSpace(_options.Username),
                Password = NullIfWhiteSpace(_options.Password),
                Token = NullIfWhiteSpace(_options.Token),
                CredsFile = NullIfWhiteSpace(_options.CredentialsFile),
                NKeyFile = NullIfWhiteSpace(_options.NKeyFile),
            },
            TlsOpts = tls,
            ConnectTimeout = _options.ConnectTimeout,
            ReconnectWaitMin = _options.RetryDelay,
            DrainSubscriptionsOnDispose = true,
            ConsumerDrainOnDisposeTimeout = TimeSpan.FromSeconds(5),
        };
    }

    private TransportEnvelope CreateEnvelope(object message, Type messageType, TransportMessageOptions? options, TransportDeliveryMode deliveryMode) =>
        _envelopes.Create(message, messageType, options, deliveryMode);

    private static NatsHeaders CreateHeaders(TransportEnvelope envelope) {
        var headers = new NatsHeaders();

        foreach(var pair in envelope.Headers) {
            headers[pair.Key] = pair.Value;
        }

        return headers;
    }

    private static TransportEnvelope CreateIncomingEnvelope(INatsJSMsg<byte[]> message) {
        var headers = ConvertHeaders(message.Headers);
        var messageType = TransportHeaders.GetMessageType(headers) ?? string.Empty;
        var deliveryMode = headers.TryGetValue(DeliveryModeHeader, out var mode) && string.Equals(mode, "send", StringComparison.Ordinal)
            ? TransportDeliveryMode.Send
            : TransportDeliveryMode.Publish;
        var partitionKey = headers.TryGetValue(TransportEnvelopeHeaders.PartitionKey, out var key) ? key : null;
        var timestamp = message.Metadata?.Timestamp ?? DateTimeOffset.UtcNow;
        var topology = new TransportTopology(message.Subject, message.Subject, message.Subject, message.Subject);

        return new TransportEnvelope(
            headers.TryGetValue(TransportEnvelopeHeaders.MessageId, out var messageId) && !StringCompat.IsNullOrWhiteSpace(messageId)
                ? messageId
                : Guid.NewGuid().ToString("N"),
            messageType,
            TransportHeaders.GetContentType(headers) ?? string.Empty,
            message.Data ?? [],
            headers.TryGetValue(TransportEnvelopeHeaders.CorrelationId, out var correlationId) ? correlationId : null,
            headers.TryGetValue(TransportEnvelopeHeaders.CausationId, out var causationId) ? causationId : null,
            headers.TryGetValue(TransportHeaders.Tenant, out var tenantId) ? tenantId : null,
            partitionKey,
            timestamp,
            headers,
            topology,
            deliveryMode) {
            MessageVersion = TransportHeaders.GetMessageVersion(headers),
        };
    }

    private static Dictionary<string, string> ConvertHeaders(NatsHeaders? headers) {
        var converted = new Dictionary<string, string>(StringComparer.Ordinal);

        if(headers is null) {
            return converted;
        }

        foreach(var header in headers) {
            var value = header.Value.ToString();

            if(!StringCompat.IsNullOrWhiteSpace(value)) {
                converted[header.Key] = value;
            }
        }

        return converted;
    }

    private INatsJSContext GetJetStream() {
        if(!_started || _stopping) {
            throw new InvalidOperationException("The NATS transport is not started. Call StartAsync before publishing.");
        }

        return _jetStream ?? throw new InvalidOperationException("The NATS JetStream context is not available.");
    }

    private static string? NullIfWhiteSpace(string? value) =>
        StringCompat.IsNullOrWhiteSpace(value) ? null : value;

    private static string Truncate(string value, int length) =>
        value.Length <= length ? value : value.Substring(0, length);

    private static NatsTransportOptions Validate(NatsTransportOptions options) {
        Guard.NotNull(options);
        ValidateUrls(options);
        ValidateTuning(options);

        if(options.EnableDeadLetter && StringCompat.IsNullOrWhiteSpace(options.DeadLetterSubjectSuffix)) {
            throw new ArgumentException("DeadLetterSubjectSuffix must not be empty when dead-lettering is enabled.", nameof(options));
        }

        if(options.Subscriptions.Any(subscription => subscription.MessageType is null || subscription.MessageType == typeof(object))) {
            throw new ArgumentException("Every NATS subscription must set a concrete MessageType.", nameof(options));
        }

        return options;
    }

    private static void ValidateUrls(NatsTransportOptions options) {
        if(StringCompat.IsNullOrWhiteSpace(options.Url)) {
            throw new ArgumentException("Url must not be empty.", nameof(options));
        }

        foreach(var value in options.Url.Split(',')) {
            var candidate = value.Trim();

            if(!Uri.TryCreate(candidate, UriKind.Absolute, out var uri) ||
               (uri.Scheme is not "nats" and not "tls")) {
                throw new ArgumentException($"Url contains an invalid NATS server address: '{candidate}'.", nameof(options));
            }
        }
    }

    private static void ValidateTuning(NatsTransportOptions options) {
        if(options.ConnectTimeout <= TimeSpan.Zero) {
            throw new ArgumentOutOfRangeException(nameof(options), options.ConnectTimeout, "ConnectTimeout must be greater than zero.");
        }

        if(options.AckWait <= TimeSpan.Zero) {
            throw new ArgumentOutOfRangeException(nameof(options), options.AckWait, "AckWait must be greater than zero.");
        }

        if(options.NakDelay < TimeSpan.Zero) {
            throw new ArgumentOutOfRangeException(nameof(options), options.NakDelay, "NakDelay must not be negative.");
        }

        if(options.MaxDeliveryAttempts < 1) {
            throw new ArgumentOutOfRangeException(nameof(options), options.MaxDeliveryAttempts, "MaxDeliveryAttempts must be at least 1.");
        }

        if(options.PrefetchCount < 1) {
            throw new ArgumentOutOfRangeException(nameof(options), options.PrefetchCount, "PrefetchCount must be at least 1.");
        }

        if(options.RetryDelay <= TimeSpan.Zero) {
            throw new ArgumentOutOfRangeException(nameof(options), options.RetryDelay, "RetryDelay must be greater than zero.");
        }
    }
}
