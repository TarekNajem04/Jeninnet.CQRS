//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//
namespace Jeninnet.CQRS.Transport.GooglePubSub;

/// <summary>
/// Google Cloud Pub/Sub <see cref="IMessageTransport"/>: one subscription per handler,
/// publish/pull, explicit acknowledgements, ordering keys, and native dead-letter topics.
/// </summary>
/// <remarks>
/// Delivery is at-least-once. A successful handler acknowledges the message; a failed handler
/// nacks it so Pub/Sub redelivers it according to the subscription's acknowledgement deadline and
/// retry policy. When <see cref="GooglePubSubTransportOptions.EnableDeadLetter"/> is true the
/// subscription carries a native dead-letter policy, so Pub/Sub forwards the message to
/// <c>{topic}-dlq</c> after <see cref="GooglePubSubTransportOptions.MaxDeliveryAttempts"/>.
/// Send and publish both publish one message; the delivery-mode attribute keeps send
/// point-to-point (only the first handler processes it) while publish fans out to every handler
/// subscription.
/// </remarks>
public sealed class GooglePubSubTransport : IMessageTransport, IAsyncDisposable, IDisposable {
    private static readonly Action<ILogger, Exception?> _consumeLoopFailed =
        LoggerMessage.Define(LogLevel.Warning, new EventId(1, "GooglePubSubConsumeLoopFailed"), "Google Pub/Sub consume loop failed; retrying.");
    private static readonly Action<ILogger, string, int, Exception?> _handlerFailed =
        LoggerMessage.Define<string, int>(LogLevel.Warning, new EventId(2, "GooglePubSubHandlerFailed"), "Google Pub/Sub handler failed for '{MessageType}' on attempt {Attempt}; nacking for redelivery or dead-lettering.");
    private static readonly Action<ILogger, string, Exception?> _decodeFailed =
        LoggerMessage.Define<string>(LogLevel.Warning, new EventId(3, "GooglePubSubDecodeFailed"), "Google Pub/Sub message '{MessageId}' could not be decoded; nacking for redelivery or dead-lettering.");

    private readonly GooglePubSubTransportOptions _options;
    private readonly IMessageTransportHandler[] _handlers;
    private readonly TransportNamingConvention _namingConvention;
    private readonly ReceiveFilterPipeline? _receivePipeline;
    private readonly MessageObserverInvoker? _observers;
    private readonly ILogger<GooglePubSubTransport>? _logger;
    private readonly TransportEnvelopeBuilder _envelopes;
    private readonly Lock _sync = new();
    private readonly SemaphoreSlim _topologyGate = new(1, 1);
    private readonly HashSet<string> _ensuredTopics = new(StringComparer.Ordinal);

    private PublisherServiceApiClient? _publisher;
    private Task[] _loops = [];
    private CancellationTokenSource? _lifetime;
    private volatile bool _started;
    private volatile bool _stopping;
    private bool _disposed;

    /// <summary>Initializes the transport from options and the registered consumer handlers.</summary>
    /// <param name="options">Connection, subscription, ordering, and dead-letter options.</param>
    /// <param name="serializer">The payload serializer used to build envelopes.</param>
    /// <param name="handlers">Consumer handlers; each gets its own subscription.</param>
    /// <param name="namingConvention">Resolves topics from message types.</param>
    /// <param name="receivePipeline">Applies endpoint filters, retry, and consumption timeout; <see langword="null"/> invokes handlers directly.</param>
    /// <param name="observers">Send, publish, and consume observers; <see langword="null"/> when observation is not configured.</param>
    /// <param name="logger">Optional logger for retryable failures.</param>
    public GooglePubSubTransport(
        IOptions<GooglePubSubTransportOptions> options,
        IMessageSerializer serializer,
        IEnumerable<IMessageTransportHandler> handlers,
        TransportNamingConvention namingConvention,
        ReceiveFilterPipeline? receivePipeline = null,
        MessageObserverInvoker? observers = null,
        ILogger<GooglePubSubTransport>? logger = null) {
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

        PublisherServiceApiClient? publisher = null;
        SubscriberServiceApiClient? subscriber = null;

        try {
            publisher = CreatePublisher();
            subscriber = CreateSubscriber();

            lock(_sync) {
                if(_stopping) {
                    throw new OperationCanceledException("The Google Pub/Sub transport stopped while creating clients.");
                }

                _publisher = publisher;
            }

            var subscriptions = ResolveSubscriptions();
            var loops = new List<Task>();

            foreach(var subscription in subscriptions) {
                var topicId = GooglePubSubTopology.TopicId(subscription.Subject!);
                var topicName = TopicName.FromProjectTopic(_options.ProjectId, topicId);
                await EnsureTopicAsync(publisher, topicName, cancellationToken).ConfigureAwait(false);

                TopicName? deadLetterTopic = null;

                if(_options.EnableDeadLetter) {
                    var deadLetterTopicId = GooglePubSubTopology.DeadLetterTopicId(topicId, _options.DeadLetterTopicSuffix);
                    deadLetterTopic = TopicName.FromProjectTopic(_options.ProjectId, deadLetterTopicId);
                    await EnsureTopicAsync(publisher, deadLetterTopic, cancellationToken).ConfigureAwait(false);
                }

                for(var handlerIndex = 0; handlerIndex < _handlers.Length; handlerIndex++) {
                    var subscriptionName = SubscriptionName.FromProjectSubscription(
                        _options.ProjectId,
                        GooglePubSubTopology.SubscriptionId(topicId, handlerIndex));
                    await EnsureSubscriptionAsync(subscriber, topicName, subscriptionName, deadLetterTopic, cancellationToken).ConfigureAwait(false);

                    var handler = _handlers[handlerIndex];
                    var index = handlerIndex;

                    loops.Add(Task.Run(
                        () => ConsumeLoopAsync(subscriber, subscriptionName, topicId, index, handler, lifetime.Token),
                        CancellationToken.None));
                }
            }

            lock(_sync) {
                if(_stopping) {
                    throw new OperationCanceledException("The Google Pub/Sub transport stopped while starting consumers.");
                }

                _loops = [.. loops];
            }
        }
        catch {
            lock(_sync) {
                _started = false;
                _stopping = true;
                _publisher = null;
                _loops = [];

                if(ReferenceEquals(_lifetime, lifetime)) {
                    _lifetime = null;
                    lifetime.Cancel();
                    lifetime.Dispose();
                }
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
            _publisher = null;
            _loops = [];
        }

        lifetime?.Cancel(); // NOSONAR: The synchronous API is intentional for the shared transport contract.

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

    private async Task ProduceAsync(
        object message,
        Type messageType,
        TransportMessageOptions? options,
        TransportDeliveryMode deliveryMode,
        CancellationToken cancellationToken) {
        Guard.NotNull(message);
        Guard.NotNull(messageType);

        var publisher = GetPublisher();
        var envelope = _envelopes.Create(message, messageType, options, deliveryMode);
        var topicName = TopicName.FromProjectTopic(_options.ProjectId, GooglePubSubTopology.TopicId(envelope.Topology.Topic));

        Task PublishCore(CancellationToken token) =>
            PublishAsync(publisher, topicName, envelope, token);

        if(deliveryMode is TransportDeliveryMode.Send) {
            await TransportOperation.SendAsync(_observers, message, messageType, envelope, PublishCore, cancellationToken).ConfigureAwait(false);
        } else {
            await TransportOperation.PublishAsync(_observers, message, messageType, envelope, PublishCore, cancellationToken).ConfigureAwait(false);
        }
    }

    private async Task PublishAsync(
        PublisherServiceApiClient publisher,
        TopicName topicName,
        TransportEnvelope envelope,
        CancellationToken cancellationToken) {
        await EnsureTopicAsync(publisher, topicName, cancellationToken).ConfigureAwait(false);

        var response = await publisher.PublishAsync(
            topicName,
            [GooglePubSubWire.CreateMessage(envelope, _options.EnableMessageOrdering)],
            cancellationToken).ConfigureAwait(false);

        if(response.MessageIds.Count == 0) {
            throw new InvalidOperationException($"Google Pub/Sub did not accept the message for topic '{topicName.TopicId}'.");
        }
    }

    private async Task ConsumeLoopAsync(
        SubscriberServiceApiClient subscriber,
        SubscriptionName subscriptionName,
        string topicId,
        int handlerIndex,
        IMessageTransportHandler handler,
        CancellationToken cancellationToken) {
        while(!cancellationToken.IsCancellationRequested) {
            try {
                var response = await subscriber.PullAsync(
                    subscriptionName,
                    _options.ReadCount,
                    cancellationToken).ConfigureAwait(false);

                if(response.ReceivedMessages.Count == 0) {
                    await Task.Delay(_options.ReadDelay, cancellationToken).ConfigureAwait(false);

                    continue;
                }

                await ProcessBatchAsync(subscriber, subscriptionName, topicId, handlerIndex, handler, response.ReceivedMessages, cancellationToken).ConfigureAwait(false);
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

    private async Task ProcessBatchAsync(
        SubscriberServiceApiClient subscriber,
        SubscriptionName subscriptionName,
        string topicId,
        int handlerIndex,
        IMessageTransportHandler handler,
        IReadOnlyList<ReceivedMessage> messages,
        CancellationToken cancellationToken) {
        foreach(var received in messages) {
            if(cancellationToken.IsCancellationRequested) {
                return;
            }

            await ProcessMessageAsync(subscriber, subscriptionName, topicId, handlerIndex, handler, received, cancellationToken).ConfigureAwait(false);
        }
    }

    private async Task ProcessMessageAsync(
        SubscriberServiceApiClient subscriber,
        SubscriptionName subscriptionName,
        string topicId,
        int handlerIndex,
        IMessageTransportHandler handler,
        ReceivedMessage received,
        CancellationToken cancellationToken) {
        TransportEnvelope envelope;

        try {
            envelope = GooglePubSubWire.ReadEnvelope(received.Message, topicId, received.DeliveryAttempt);
        }
        catch(Exception exception) when(exception is not OperationCanceledException) {
            if(_logger is not null) {
                _decodeFailed(_logger, received.Message?.MessageId ?? string.Empty, exception);
            }

            await NackAsync(subscriber, subscriptionName, received.AckId, cancellationToken).ConfigureAwait(false);

            return;
        }

        if(envelope.DeliveryMode is TransportDeliveryMode.Send && handlerIndex is not 0) {
            await AckAsync(subscriber, subscriptionName, received.AckId, cancellationToken).ConfigureAwait(false);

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
            if(_logger is not null) {
                _handlerFailed(_logger, envelope.MessageType, received.DeliveryAttempt, exception);
            }

            await NackAsync(subscriber, subscriptionName, received.AckId, cancellationToken).ConfigureAwait(false);

            return;
        }

        await AckAsync(subscriber, subscriptionName, received.AckId, cancellationToken).ConfigureAwait(false);
    }

    private static async Task AckAsync(
        SubscriberServiceApiClient subscriber,
        SubscriptionName subscriptionName,
        string ackId,
        CancellationToken cancellationToken) {
        await subscriber.AcknowledgeAsync(subscriptionName, [ackId], cancellationToken).ConfigureAwait(false);
    }

    private static async Task NackAsync(
        SubscriberServiceApiClient subscriber,
        SubscriptionName subscriptionName,
        string ackId,
        CancellationToken cancellationToken) {
        await subscriber.ModifyAckDeadlineAsync(subscriptionName, [ackId], 0, cancellationToken).ConfigureAwait(false);
    }

    private async Task EnsureTopicAsync(
        PublisherServiceApiClient publisher,
        TopicName topicName,
        CancellationToken cancellationToken) {
        if(!_options.CreateTopology) {
            return;
        }

        await _topologyGate.WaitAsync(cancellationToken).ConfigureAwait(false);

        try {
            if(_ensuredTopics.Contains(topicName.ToString())) {
                return;
            }

            try {
                await publisher.CreateTopicAsync(topicName, cancellationToken).ConfigureAwait(false);
            }
            catch(RpcException exception) when(exception.StatusCode is StatusCode.AlreadyExists) {
                // The topic is shared by every host that uses the same naming convention.
            }

            _ensuredTopics.Add(topicName.ToString());
        }
        finally {
            _topologyGate.Release();
        }
    }

    private async Task EnsureSubscriptionAsync(
        SubscriberServiceApiClient subscriber,
        TopicName topicName,
        SubscriptionName subscriptionName,
        TopicName? deadLetterTopic,
        CancellationToken cancellationToken) {
        if(!_options.CreateTopology) {
            return;
        }

        var subscription = new Subscription {
            Name = subscriptionName.ToString(),
            Topic = topicName.ToString(),
            AckDeadlineSeconds = _options.AckDeadlineSeconds,
            EnableMessageOrdering = _options.EnableMessageOrdering,
        };

        if(deadLetterTopic is not null) {
            subscription.DeadLetterPolicy = new DeadLetterPolicy {
                DeadLetterTopic = deadLetterTopic.ToString(),
                MaxDeliveryAttempts = _options.MaxDeliveryAttempts,
            };
        }

        try {
            await subscriber.CreateSubscriptionAsync(subscription, cancellationToken).ConfigureAwait(false);
        }
        catch(RpcException exception) when(exception.StatusCode is StatusCode.AlreadyExists) {
            // Reuse the existing subscription and its acknowledgement/dead-letter settings.
        }
    }

    private PublisherServiceApiClient CreatePublisher() {
        var builder = new PublisherServiceApiClientBuilder();
        ConfigurePublisher(builder);

        return builder.Build();
    }

    private SubscriberServiceApiClient CreateSubscriber() {
        var builder = new SubscriberServiceApiClientBuilder();
        ConfigureSubscriber(builder);

        return builder.Build();
    }

    private void ConfigurePublisher(PublisherServiceApiClientBuilder builder) =>
        ConfigureClient(
            builder,
            static (target, value) => target.Endpoint = value,
            static (target, value) => target.ChannelCredentials = value,
            static (target, value) => target.EmulatorDetection = value,
            static (target, value) => target.GoogleCredential = value);

    private void ConfigureSubscriber(SubscriberServiceApiClientBuilder builder) =>
        ConfigureClient(
            builder,
            static (target, value) => target.Endpoint = value,
            static (target, value) => target.ChannelCredentials = value,
            static (target, value) => target.EmulatorDetection = value,
            static (target, value) => target.GoogleCredential = value);

    private void ConfigureClient<TBuilder>(
        TBuilder builder,
        Action<TBuilder, string> setEndpoint,
        Action<TBuilder, ChannelCredentials> setChannelCredentials,
        Action<TBuilder, EmulatorDetection> setEmulatorDetection,
        Action<TBuilder, GoogleCredential> setGoogleCredential) {
        if(!StringCompat.IsNullOrWhiteSpace(_options.EmulatorHost)) {
            setEndpoint(builder, _options.EmulatorHost);
            setChannelCredentials(builder, ChannelCredentials.Insecure);
            setEmulatorDetection(builder, EmulatorDetection.None);

            return;
        }

        setEmulatorDetection(builder, EmulatorDetection.EmulatorOrProduction);

        if(!StringCompat.IsNullOrWhiteSpace(_options.Endpoint)) {
            setEndpoint(builder, _options.Endpoint);
        }

        if(!StringCompat.IsNullOrWhiteSpace(_options.CredentialsPath)) {
            setGoogleCredential(builder, CredentialFactory.FromFile<ServiceAccountCredential>(_options.CredentialsPath).ToGoogleCredential());
        } else if(!StringCompat.IsNullOrWhiteSpace(_options.JsonCredentials)) {
            setGoogleCredential(builder, CredentialFactory.FromJson<ServiceAccountCredential>(_options.JsonCredentials).ToGoogleCredential());
        }
    }

    private List<GooglePubSubSubscription> ResolveSubscriptions() {
        var resolved = new List<GooglePubSubSubscription>(_options.Subscriptions.Count);
        var seen = new HashSet<string>(StringComparer.Ordinal);

        foreach(var subscription in _options.Subscriptions) {
            var explicitSubject = subscription.Subject;
            var subject = StringCompat.IsNullOrWhiteSpace(explicitSubject)
                ? _namingConvention.Describe(subscription.MessageType).Topic
                : explicitSubject;

            if(seen.Add($"{subscription.MessageType.FullName}|{subject}")) {
                resolved.Add(new GooglePubSubSubscription {
                    MessageType = subscription.MessageType,
                    Subject = subject,
                });
            }
        }

        return resolved;
    }

    private PublisherServiceApiClient GetPublisher() {
        if(!_started || _stopping) {
            throw new InvalidOperationException("The Google Pub/Sub transport is not started. Call StartAsync before publishing.");
        }

        return _publisher ?? throw new InvalidOperationException("The Google Pub/Sub publisher is not available.");
    }

    private static GooglePubSubTransportOptions Validate(GooglePubSubTransportOptions options) {
        Guard.NotNull(options);
        ValidateEndpoints(options);
        ValidateTuning(options);

        return options;
    }

    private static void ValidateEndpoints(GooglePubSubTransportOptions options) {
        if(StringCompat.IsNullOrWhiteSpace(options.ProjectId)) {
            throw new ArgumentException("ProjectId must not be empty.", nameof(options));
        }

        if(!StringCompat.IsNullOrWhiteSpace(options.CredentialsPath) &&
           !StringCompat.IsNullOrWhiteSpace(options.JsonCredentials)) {
            throw new ArgumentException("Set either CredentialsPath or JsonCredentials, not both.", nameof(options));
        }

        if(!StringCompat.IsNullOrWhiteSpace(options.EmulatorHost) &&
           (!StringCompat.IsNullOrWhiteSpace(options.Endpoint) ||
            !StringCompat.IsNullOrWhiteSpace(options.CredentialsPath) ||
            !StringCompat.IsNullOrWhiteSpace(options.JsonCredentials))) {
            throw new ArgumentException("EmulatorHost cannot be combined with Endpoint or credentials.", nameof(options));
        }

        if(options.EnableDeadLetter && StringCompat.IsNullOrWhiteSpace(options.DeadLetterTopicSuffix)) {
            throw new ArgumentException("DeadLetterTopicSuffix must not be empty when dead-lettering is enabled.", nameof(options));
        }

        if(options.Subscriptions.Any(subscription => subscription.MessageType is null || subscription.MessageType == typeof(object))) {
            throw new ArgumentException("Every Google Pub/Sub subscription must set a concrete MessageType.", nameof(options));
        }
    }

    private static void ValidateTuning(GooglePubSubTransportOptions options) {
        if(options.AckDeadlineSeconds is < 10 or > 600) {
            throw new ArgumentOutOfRangeException(nameof(options), options.AckDeadlineSeconds, "AckDeadlineSeconds must be between 10 and 600.");
        }

        if(options.ReadCount is < 1 or > 1000) {
            throw new ArgumentOutOfRangeException(nameof(options), options.ReadCount, "ReadCount must be between 1 and 1000.");
        }

        if(options.ReadDelay <= TimeSpan.Zero) {
            throw new ArgumentOutOfRangeException(nameof(options), options.ReadDelay, "ReadDelay must be greater than zero.");
        }

        if(options.RetryDelay <= TimeSpan.Zero) {
            throw new ArgumentOutOfRangeException(nameof(options), options.RetryDelay, "RetryDelay must be greater than zero.");
        }

        if(options.MaxDeliveryAttempts is < 5 or > 100) {
            throw new ArgumentOutOfRangeException(nameof(options), options.MaxDeliveryAttempts, "MaxDeliveryAttempts must be between 5 and 100.");
        }
    }
}
