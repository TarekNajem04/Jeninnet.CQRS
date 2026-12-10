//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//
namespace Jeninnet.CQRS.Transport.Grpc;

/// <summary>
/// gRPC <see cref="IMessageTransport"/>: unary send/publish and one server-streaming subscription
/// per handler. The shared envelope is mapped to a generated protobuf contract; payload bytes and
/// metadata stay serializer- and broker-neutral.
/// </summary>
/// <remarks>
/// Send is point-to-point and publish fans out to every connected subscriber for the message type
/// and subject. A server-streaming subscription is at-most-once once a message is written to it;
/// combine it with the durable outbox/inbox and idempotent handlers when redelivery is required.
/// Deadlines apply to unary calls; cancellation and stream loss are surfaced per the configured
/// retry policy.
/// </remarks>
public sealed class GrpcTransport : IMessageTransport, IAsyncDisposable, IDisposable {
    private static readonly Action<ILogger, Exception?> _subscriptionLoopFailed =
        LoggerMessage.Define(LogLevel.Warning, new EventId(1, "GrpcSubscriptionLoopFailed"), "gRPC subscription stream failed; retrying.");
    private static readonly Action<ILogger, string, Exception?> _handlerFailed =
        LoggerMessage.Define<string>(LogLevel.Warning, new EventId(2, "GrpcHandlerFailed"), "gRPC handler failed for '{MessageType}'.");

    private readonly GrpcTransportOptions _options;
    private readonly IMessageTransportHandler[] _handlers;
    private readonly TransportNamingConvention _namingConvention;
    private readonly ReceiveFilterPipeline? _receivePipeline;
    private readonly MessageObserverInvoker? _observers;
    private readonly ILogger<GrpcTransport>? _logger;
    private readonly TransportEnvelopeBuilder _envelopes;
    private readonly string _subscriberId;
    private readonly Lock _sync = new();

    private GrpcChannel? _channel;
    private CqrsTransport.CqrsTransportClient? _client;
    private Task[] _loops = [];
    private CancellationTokenSource? _lifetime;
    private volatile bool _started;
    private volatile bool _stopping;
    private bool _disposed;

    /// <summary>Initializes the transport from options and the registered consumer handlers.</summary>
    /// <param name="options">Address, deadline, metadata, and subscription options.</param>
    /// <param name="serializer">The payload serializer used to build envelopes.</param>
    /// <param name="handlers">Consumer handlers; each opens one subscription per message type.</param>
    /// <param name="namingConvention">Resolves the default subject for a message type.</param>
    /// <param name="receivePipeline">Applies endpoint filters, retry, and consumption timeout; <see langword="null"/> invokes handlers directly.</param>
    /// <param name="observers">Send, publish, and consume observers; <see langword="null"/> when observation is not configured.</param>
    /// <param name="logger">Optional logger for retryable failures.</param>
    public GrpcTransport(
        IOptions<GrpcTransportOptions> options,
        IMessageSerializer serializer,
        IEnumerable<IMessageTransportHandler> handlers,
        TransportNamingConvention namingConvention,
        ReceiveFilterPipeline? receivePipeline = null,
        MessageObserverInvoker? observers = null,
        ILogger<GrpcTransport>? logger = null) {
        _options = Validate((options ?? throw new ArgumentNullException(nameof(options))).Value);
        var payloadSerializer = serializer ?? throw new ArgumentNullException(nameof(serializer));
        _handlers = handlers?.ToArray() ?? [];
        _namingConvention = namingConvention ?? throw new ArgumentNullException(nameof(namingConvention));
        _receivePipeline = receivePipeline;
        _observers = observers;
        _logger = logger;
        _envelopes = TransportEnvelopeBuilders.ForBroker(payloadSerializer, _namingConvention.Describe);
        _subscriberId = StringCompat.IsNullOrWhiteSpace(_options.SubscriberId)
            ? $"{Environment.MachineName}:{Environment.ProcessId}:{Guid.NewGuid():N}"
            : _options.SubscriberId;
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

        GrpcChannel? channel = null;

        try {
            channel = CreateChannel();
            var client = new CqrsTransport.CqrsTransportClient(channel);

            lock(_sync) {
                if(_stopping) {
                    throw new OperationCanceledException("The gRPC transport stopped while creating the channel.");
                }

                _channel = channel;
                _client = client;
            }

            var loops = new List<Task>();
            var ready = new List<Task>();

            foreach(var subscription in ResolveSubscriptions()) {
                for(var handlerIndex = 0; handlerIndex < _handlers.Length; handlerIndex++) {
                    var readiness = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                    var handler = _handlers[handlerIndex];
                    var index = handlerIndex;

                    ready.Add(readiness.Task);
                    loops.Add(Task.Run(
                        () => SubscriptionLoopAsync(client, subscription, index, handler, readiness, lifetime.Token),
                        CancellationToken.None));
                }
            }

            lock(_sync) {
                if(_stopping) {
                    throw new OperationCanceledException("The gRPC transport stopped while starting subscriptions.");
                }

                _loops = [.. loops];
            }

            if(ready.Count > 0) {
                try {
                    await Task.WhenAll(ready).WaitAsync(_options.ConnectTimeout, cancellationToken).ConfigureAwait(false);
                }
                catch(TimeoutException) {
                    throw new TimeoutException(
                        $"The gRPC transport did not establish {ready.Count} subscription(s) within {_options.ConnectTimeout}.");
                }
            }
        }
        catch {
            lock(_sync) {
                _started = false;
                _stopping = true;
                _channel = null;
                _client = null;
                _loops = [];

                if(ReferenceEquals(_lifetime, lifetime)) {
                    _lifetime = null;
                    lifetime.Cancel();
                    lifetime.Dispose();
                }
            }

            channel?.Dispose();
            throw;
        }
    }

    /// <inheritdoc />
    public async Task StopAsync(CancellationToken cancellationToken = default) {
        CancellationTokenSource? lifetime;
        GrpcChannel? channel;
        Task[] loops;

        lock(_sync) {
            _stopping = true;
            _started = false;
            lifetime = _lifetime;
            channel = _channel;
            loops = _loops;
            _lifetime = null;
            _channel = null;
            _client = null;
            _loops = [];
        }

        lifetime?.Cancel(); // NOSONAR: The synchronous API is intentional for net10.0/net11.0 compatibility.

        try {
            if(loops.Length > 0) {
                try {
                    await Task.WhenAll(loops).WaitAsync(TimeSpan.FromSeconds(10), cancellationToken).ConfigureAwait(false);
                }
                catch(Exception exception) {
                    if(_logger is not null) {
                        _subscriptionLoopFailed(_logger, exception);
                    }
                }
            }
        }
        finally {
            channel?.Dispose();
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

        var client = GetClient();
        var envelope = CreateEnvelope(message, messageType, options, deliveryMode);
        var request = GrpcProtocolMapper.ToRequest(envelope);

        Task CallAsync(CancellationToken token) => CallSendAsync(client, request, token);

        if(deliveryMode is TransportDeliveryMode.Send) {
            await TransportOperation.SendAsync(_observers, message, messageType, envelope, CallAsync, cancellationToken).ConfigureAwait(false);
        } else {
            await TransportOperation.PublishAsync(_observers, message, messageType, envelope, CallAsync, cancellationToken).ConfigureAwait(false);
        }
    }

    private async Task CallSendAsync(CqrsTransport.CqrsTransportClient client, TransportRequest request, CancellationToken cancellationToken) {
        try {
            var reply = await client.SendAsync(
                request,
                CreateMetadata(),
                GetDeadline(),
                cancellationToken).ConfigureAwait(false);

            if(!reply.Accepted) {
                throw new GrpcTransportException(
                    reply.Error ?? "The gRPC server rejected the message.",
                    StatusCode.FailedPrecondition);
            }
        }
        catch(RpcException exception) when(exception.StatusCode is StatusCode.Cancelled && cancellationToken.IsCancellationRequested) {
            throw new OperationCanceledException(cancellationToken);
        }
        catch(RpcException exception) {
            throw new GrpcTransportException(
                exception.Status.Detail,
                exception.StatusCode,
                exception.Status.Detail,
                exception);
        }
    }

    private async Task<bool> HandleStreamAsync(
        IAsyncStreamReader<TransportMessage> stream,
        IMessageTransportHandler handler,
        TaskCompletionSource readiness,
        bool subscribed,
        CancellationToken cancellationToken) {
        await foreach(var message in stream.ReadAllAsync(cancellationToken).ConfigureAwait(false)) {
            if(message.Subscribed) {
                if(!subscribed) {
                    subscribed = true;
                    readiness.TrySetResult();
                }

                continue;
            }

            if(message.Envelope is null) {
                continue;
            }

            var envelope = GrpcProtocolMapper.FromRequest(message.Envelope);
            await InvokeHandlerAsync(handler, envelope, cancellationToken).ConfigureAwait(false);
        }

        return subscribed;
    }

    private static void CancelReadiness(TaskCompletionSource readiness, bool subscribed, CancellationToken cancellationToken) {
        if(!subscribed) {
            readiness.TrySetCanceled(cancellationToken);
        }
    }

    private async Task SubscriptionLoopAsync(
        CqrsTransport.CqrsTransportClient client,
        GrpcSubscription subscription,
        int handlerIndex,
        IMessageTransportHandler handler,
        TaskCompletionSource readiness,
        CancellationToken cancellationToken) {
        var messageType = subscription.MessageType;
        var subject = subscription.Subject!;
        var subscriberId = $"{_subscriberId}:{messageType.Name}:{handlerIndex}";
        var subscribed = false;

        while(!cancellationToken.IsCancellationRequested) {
            try {
                using var call = client.Subscribe(
                    new SubscribeRequest {
                        MessageType = messageType.AssemblyQualifiedName ?? messageType.FullName ?? messageType.Name,
                        SubscriberId = subscriberId,
                        Subject = subject,
                    },
                    CreateMetadata(),
                    deadline: null,
                    cancellationToken: cancellationToken);

                subscribed = await HandleStreamAsync(call.ResponseStream, handler, readiness, subscribed, cancellationToken).ConfigureAwait(false);

                if(!subscribed) {
                    readiness.TrySetException(new GrpcTransportException(
                        "The subscription stream ended before the readiness acknowledgement.",
                        StatusCode.Unavailable));
                }

                return;
            }
            catch(OperationCanceledException) when(cancellationToken.IsCancellationRequested) {
                CancelReadiness(readiness, subscribed, cancellationToken);

                return;
            }
            catch(RpcException exception) when(exception.StatusCode is StatusCode.Cancelled && cancellationToken.IsCancellationRequested) {
                CancelReadiness(readiness, subscribed, cancellationToken);

                return;
            }
            catch(Exception exception) {
                if(await HandleSubscriptionFailureAsync(exception, readiness, subscribed, cancellationToken).ConfigureAwait(false)) {
                    return;
                }
            }
        }

        CancelReadiness(readiness, subscribed, cancellationToken);
    }

    private async Task<bool> HandleSubscriptionFailureAsync(
        Exception exception,
        TaskCompletionSource readiness,
        bool subscribed,
        CancellationToken cancellationToken) {
        if(_logger is not null) {
            _subscriptionLoopFailed(_logger, exception);
        }

        try {
            await Task.Delay(_options.RetryDelay, cancellationToken).ConfigureAwait(false);

            return false;
        }
        catch(OperationCanceledException) {
            CancelReadiness(readiness, subscribed, cancellationToken);

            return true;
        }
    }

    private async Task InvokeHandlerAsync(IMessageTransportHandler handler, TransportEnvelope envelope, CancellationToken cancellationToken) {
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
                _handlerFailed(_logger, envelope.MessageType, exception);
            }
        }
    }

    private GrpcChannel CreateChannel() {
        var channelOptions = new GrpcChannelOptions();
        _options.ConfigureChannel?.Invoke(channelOptions);

        return GrpcChannel.ForAddress(_options.Address, channelOptions);
    }

    private Metadata CreateMetadata() {
        var metadata = new Metadata();

        foreach(var pair in _options.Metadata) {
            metadata.Add(pair.Key.ToLowerInvariant(), pair.Value);
        }

        return metadata;
    }

    private DateTime? GetDeadline() =>
        _options.Deadline is { } deadline && deadline != Timeout.InfiniteTimeSpan && deadline > TimeSpan.Zero
            ? DateTime.UtcNow + deadline
            : null;

    private List<GrpcSubscription> ResolveSubscriptions() {
        var resolved = new List<GrpcSubscription>(_options.Subscriptions.Count);
        var seen = new HashSet<string>(StringComparer.Ordinal);

        foreach(var subscription in _options.Subscriptions) {
            var explicitSubject = subscription.Subject;
            var subject = StringCompat.IsNullOrWhiteSpace(explicitSubject)
                ? _namingConvention.Describe(subscription.MessageType).Topic
                : explicitSubject;

            if(seen.Add($"{subscription.MessageType.FullName}|{subject}")) {
                resolved.Add(new GrpcSubscription {
                    MessageType = subscription.MessageType,
                    Subject = subject,
                });
            }
        }

        return resolved;
    }

    private CqrsTransport.CqrsTransportClient GetClient() {
        if(!_started || _stopping) {
            throw new InvalidOperationException("The gRPC transport is not started. Call StartAsync before publishing.");
        }

        return _client ?? throw new InvalidOperationException("The gRPC client is not available.");
    }

    private TransportEnvelope CreateEnvelope(object message, Type messageType, TransportMessageOptions? options, TransportDeliveryMode deliveryMode) =>
        _envelopes.Create(message, messageType, options, deliveryMode);

    private static GrpcTransportOptions Validate(GrpcTransportOptions options) {
        Guard.NotNull(options);

        if(StringCompat.IsNullOrWhiteSpace(options.Address) ||
           !Uri.TryCreate(options.Address, UriKind.Absolute, out var address) ||
           (address.Scheme is not "http" and not "https")) {
            throw new ArgumentException("Address must be an absolute http or https gRPC endpoint.", nameof(options));
        }

        if(options.Deadline is { } deadline &&
           deadline != Timeout.InfiniteTimeSpan &&
           deadline <= TimeSpan.Zero) {
            throw new ArgumentOutOfRangeException(nameof(options), deadline, "Deadline must be positive, null, or Timeout.InfiniteTimeSpan.");
        }

        if(options.ConnectTimeout <= TimeSpan.Zero) {
            throw new ArgumentOutOfRangeException(nameof(options), options.ConnectTimeout, "ConnectTimeout must be greater than zero.");
        }

        if(options.RetryDelay <= TimeSpan.Zero) {
            throw new ArgumentOutOfRangeException(nameof(options), options.RetryDelay, "RetryDelay must be greater than zero.");
        }

        if(options.Subscriptions.Any(subscription => subscription.MessageType is null || subscription.MessageType == typeof(object))) {
            throw new ArgumentException("Every gRPC subscription must set a concrete MessageType.", nameof(options));
        }

        return options;
    }
}
