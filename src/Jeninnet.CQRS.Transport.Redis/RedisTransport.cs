//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//
namespace Jeninnet.CQRS.Transport.Redis;

/// <summary>
/// Redis Streams <see cref="IMessageTransport"/>: one consumer group per handler, explicit
/// acknowledgements, pending-entry recovery through <c>XAUTOCLAIM</c>, and an explicit dead-letter
/// stream.
/// </summary>
/// <remarks>
/// Delivery is at-least-once. A successful handler acknowledges the entry; a failed handler leaves
/// it pending so recovery can claim and redeliver it after
/// <see cref="RedisTransportOptions.ClaimIdleTime"/>. After
/// <see cref="RedisTransportOptions.MaxDeliveryAttempts"/> the entry is written to the
/// <c>{stream}.dlq</c> stream and acknowledged. Send and publish both add one stream entry; the
/// delivery-mode field keeps send point-to-point (only the first handler handles it) while publish
/// fans out to every handler.
/// </remarks>
public sealed class RedisTransport : IMessageTransport, IAsyncDisposable, IDisposable {
    private static readonly Action<ILogger, Exception?> _consumeLoopFailed =
        LoggerMessage.Define(LogLevel.Warning, new EventId(1, "RedisConsumeLoopFailed"), "Redis consume loop failed; retrying.");
    private static readonly Action<ILogger, string, int, Exception?> _handlerFailed =
        LoggerMessage.Define<string, int>(LogLevel.Warning, new EventId(2, "RedisHandlerFailed"), "Redis handler failed for '{MessageType}' on attempt {Attempt}; recovery will retry or dead-letter it.");
    private static readonly Action<ILogger, string, Exception?> _decodeFailed =
        LoggerMessage.Define<string>(LogLevel.Warning, new EventId(3, "RedisDecodeFailed"), "Redis entry '{EntryId}' could not be decoded; recovery will retry or dead-letter it.");
    private static readonly Action<ILogger, string, Exception?> _deadLetterFailed =
        LoggerMessage.Define<string>(LogLevel.Error, new EventId(4, "RedisDeadLetterFailed"), "Redis dead-letter write failed for '{Stream}'; the entry stays pending.");

    private readonly RedisTransportOptions _options;
    private readonly IMessageTransportHandler[] _handlers;
    private readonly TransportNamingConvention _namingConvention;
    private readonly ReceiveFilterPipeline? _receivePipeline;
    private readonly MessageObserverInvoker? _observers;
    private readonly ILogger<RedisTransport>? _logger;
    private readonly TransportEnvelopeBuilder _envelopes;
    private readonly string _consumerName;
    private readonly Lock _sync = new();

    private ConnectionMultiplexer? _connection;
    private IDatabase? _database;
    private Task[] _loops = [];
    private CancellationTokenSource? _lifetime;
    private volatile bool _started;
    private volatile bool _stopping;
    private bool _disposed;

    private readonly record struct RedisDelivery(
        IDatabase Database,
        string Stream,
        string Group,
        int HandlerIndex,
        IMessageTransportHandler Handler,
        StreamEntry Entry,
        int Attempt);

    private readonly record struct RedisConsumerContext(
        IDatabase Database,
        string Stream,
        string Group,
        int HandlerIndex,
        IMessageTransportHandler Handler);

    /// <summary>Initializes the transport from options and the registered consumer handlers.</summary>
    /// <param name="options">Connection, consumer-group, recovery, and dead-letter options.</param>
    /// <param name="serializer">The payload serializer used to build envelopes.</param>
    /// <param name="handlers">Consumer handlers; each gets its own consumer group.</param>
    /// <param name="namingConvention">Resolves stream names from message types.</param>
    /// <param name="receivePipeline">Applies endpoint filters, retry, and consumption timeout; <see langword="null"/> invokes handlers directly.</param>
    /// <param name="observers">Send, publish, and consume observers; <see langword="null"/> when observation is not configured.</param>
    /// <param name="logger">Optional logger for retryable failures.</param>
    public RedisTransport(
        IOptions<RedisTransportOptions> options,
        IMessageSerializer serializer,
        IEnumerable<IMessageTransportHandler> handlers,
        TransportNamingConvention namingConvention,
        ReceiveFilterPipeline? receivePipeline = null,
        MessageObserverInvoker? observers = null,
        ILogger<RedisTransport>? logger = null) {
        _options = Validate((options ?? throw new ArgumentNullException(nameof(options))).Value);
        var payloadSerializer = serializer ?? throw new ArgumentNullException(nameof(serializer));
        _handlers = handlers?.ToArray() ?? [];
        _namingConvention = namingConvention ?? throw new ArgumentNullException(nameof(namingConvention));
        _receivePipeline = receivePipeline;
        _observers = observers;
        _logger = logger;
        _envelopes = TransportEnvelopeBuilders.ForBroker(payloadSerializer, _namingConvention.Describe);
        _consumerName = StringCompat.IsNullOrWhiteSpace(_options.ConsumerName)
            ? $"{Environment.MachineName}:{Guid.NewGuid():N}"
            : _options.ConsumerName;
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

        ConnectionMultiplexer? connection = null;

        try {
            connection = await ConnectionMultiplexer.ConnectAsync(CreateConfiguration()).ConfigureAwait(false);
            var database = connection.GetDatabase();

            await database.PingAsync().WaitAsync(_options.ConnectTimeout, cancellationToken).ConfigureAwait(false);

            lock(_sync) {
                if(_stopping) {
                    throw new OperationCanceledException("The Redis transport stopped while connecting.");
                }

                _connection = connection;
                _database = database;
            }

            var subscriptions = ResolveSubscriptions();
            var loops = new List<Task>();

            foreach(var subject in subscriptions.Select(static subscription => subscription.Subject!)) {
                for(var handlerIndex = 0; handlerIndex < _handlers.Length; handlerIndex++) {
                    var group = RedisTransportTopology.ConsumerGroup(subject, handlerIndex);
                    await EnsureConsumerGroupAsync(database, subject, group, cancellationToken).ConfigureAwait(false);

                    var handler = _handlers[handlerIndex];
                    var index = handlerIndex;

                    loops.Add(Task.Run(
                        () => ConsumeLoopAsync(database, subject, group, index, handler, lifetime.Token),
                        CancellationToken.None));
                }
            }

            lock(_sync) {
                if(_stopping) {
                    throw new OperationCanceledException("The Redis transport stopped while starting consumers.");
                }

                _loops = [.. loops];
            }
        }
        catch {
            lock(_sync) {
                _started = false;
                _stopping = true;
                _connection = null;
                _database = null;
                _loops = [];

                if(ReferenceEquals(_lifetime, lifetime)) {
                    _lifetime = null;
                    lifetime.Cancel();
                    lifetime.Dispose();
                }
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
        ConnectionMultiplexer? connection;
        Task[] loops;

        lock(_sync) {
            _stopping = true;
            _started = false;
            lifetime = _lifetime;
            connection = _connection;
            loops = _loops;
            _lifetime = null;
            _connection = null;
            _database = null;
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

    private async Task ProduceAsync(
        object message,
        Type messageType,
        TransportMessageOptions? options,
        TransportDeliveryMode deliveryMode,
        CancellationToken cancellationToken) {
        Guard.NotNull(message);
        Guard.NotNull(messageType);

        var database = GetDatabase();
        var envelope = _envelopes.Create(message, messageType, options, deliveryMode);
        var stream = envelope.Topology.Topic;

        Task AddAsync(CancellationToken token) =>
            AddToStreamAsync(database, stream, RedisTransportWire.CreateFields(envelope), token);

        if(deliveryMode is TransportDeliveryMode.Send) {
            await TransportOperation.SendAsync(_observers, message, messageType, envelope, AddAsync, cancellationToken).ConfigureAwait(false);
        } else {
            await TransportOperation.PublishAsync(_observers, message, messageType, envelope, AddAsync, cancellationToken).ConfigureAwait(false);
        }
    }

    private static async Task AddToStreamAsync(
        IDatabase database,
        string stream,
        NameValueEntry[] fields,
        CancellationToken cancellationToken) {
        cancellationToken.ThrowIfCancellationRequested();

        var id = await database.StreamAddAsync(stream, fields).ConfigureAwait(false);

        if(id.IsNull) {
            throw new InvalidOperationException($"Redis did not accept the entry for stream '{stream}'.");
        }
    }

    private async Task ConsumeLoopAsync(
        IDatabase database,
        string stream,
        string group,
        int handlerIndex,
        IMessageTransportHandler handler,
        CancellationToken cancellationToken) {
        var subscription = new RedisConsumerContext(database, stream, group, handlerIndex, handler);
        var recoveryCursor = (RedisValue)"0-0";
        var nextRecovery = DateTimeOffset.UtcNow;
        var claimIdleMilliseconds = (long)Math.Min(int.MaxValue, Math.Ceiling(_options.ClaimIdleTime.TotalMilliseconds));

        while(!cancellationToken.IsCancellationRequested) {
            try {
                var (recovered, cursor, next) = await RecoverPendingAsync(
                    subscription,
                    recoveryCursor,
                    nextRecovery,
                    claimIdleMilliseconds,
                    cancellationToken).ConfigureAwait(false);
                recoveryCursor = cursor;
                nextRecovery = next;

                var processed = recovered || await ProcessNewEntriesAsync(subscription, cancellationToken).ConfigureAwait(false);

                if(!processed) {
                    await Task.Delay(_options.ReadDelay, cancellationToken).ConfigureAwait(false);
                }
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

    private async Task<(bool Processed, RedisValue Cursor, DateTimeOffset NextRecovery)> RecoverPendingAsync(
        RedisConsumerContext subscription,
        RedisValue recoveryCursor,
        DateTimeOffset nextRecovery,
        long claimIdleMilliseconds,
        CancellationToken cancellationToken) {
        var processed = false;
        var now = DateTimeOffset.UtcNow;

        if(recoveryCursor.ToString() != "0-0" || now >= nextRecovery) {
            var claim = await subscription.Database.StreamAutoClaimAsync(
                subscription.Stream,
                subscription.Group,
                _consumerName,
                claimIdleMilliseconds,
                recoveryCursor,
                _options.ReadCount).ConfigureAwait(false);

            if(!claim.IsNull) {
                recoveryCursor = claim.NextStartId.IsNull ? (RedisValue)"0-0" : claim.NextStartId;

                foreach(var entry in claim.ClaimedEntries) {
                    processed = true;
                    var attempt = await GetDeliveryAttemptAsync(subscription.Database, subscription.Stream, subscription.Group, entry.Id).ConfigureAwait(false);
                    await ProcessEntryAsync(new RedisDelivery(subscription.Database, subscription.Stream, subscription.Group, subscription.HandlerIndex, subscription.Handler, entry, attempt), cancellationToken).ConfigureAwait(false);
                }
            } else {
                recoveryCursor = "0-0";
            }

            if(recoveryCursor.ToString() == "0-0") {
                nextRecovery = DateTimeOffset.UtcNow + _options.RecoveryInterval;
            }
        }

        return (processed, recoveryCursor, nextRecovery);
    }

    private async Task<bool> ProcessNewEntriesAsync(RedisConsumerContext subscription, CancellationToken cancellationToken) {
        var entries = await subscription.Database.StreamReadGroupAsync(
            subscription.Stream,
            subscription.Group,
            _consumerName,
            StreamPosition.NewMessages,
            _options.ReadCount).ConfigureAwait(false);

        if(entries is not { Length: > 0 }) {
            return false;
        }

        foreach(var entry in entries) {
            await ProcessEntryAsync(new RedisDelivery(subscription.Database, subscription.Stream, subscription.Group, subscription.HandlerIndex, subscription.Handler, entry, 1), cancellationToken).ConfigureAwait(false);
        }

        return true;
    }

    private async Task ProcessEntryAsync(RedisDelivery delivery, CancellationToken cancellationToken) {
        TransportEnvelope envelope;

        try {
            envelope = RedisTransportWire.ReadEnvelope(delivery.Entry, delivery.Stream);
        }
        catch(Exception exception) when(exception is not OperationCanceledException) {
            await HandleDecodeFailureAsync(delivery.Database, delivery.Stream, delivery.Group, delivery.Entry, delivery.Attempt, exception).ConfigureAwait(false);

            return;
        }

        if(envelope.DeliveryMode is TransportDeliveryMode.Send && delivery.HandlerIndex is not 0) {
            await AcknowledgeAsync(delivery.Database, delivery.Stream, delivery.Group, delivery.Entry.Id).ConfigureAwait(false);

            return;
        }

        try {
            if(_receivePipeline is null) {
                await delivery.Handler.HandleAsync(envelope, cancellationToken).ConfigureAwait(false);
            } else {
                await _receivePipeline.HandleAsync(delivery.Handler, envelope, cancellationToken).ConfigureAwait(false);
            }
        }
        catch(OperationCanceledException) when(cancellationToken.IsCancellationRequested) {
            throw;
        }
        catch(Exception exception) {
            await HandleFailureAsync(delivery.Database, delivery.Stream, delivery.Group, delivery.Entry, envelope, delivery.Attempt, exception).ConfigureAwait(false);

            return;
        }

        await AcknowledgeAsync(delivery.Database, delivery.Stream, delivery.Group, delivery.Entry.Id).ConfigureAwait(false);
    }

    private async Task HandleFailureAsync(
        IDatabase database,
        string stream,
        string group,
        StreamEntry entry,
        TransportEnvelope envelope,
        int attempt,
        Exception error) {
        if(_logger is not null) {
            _handlerFailed(_logger, envelope.MessageType, attempt, error);
        }

        if(RedisDeliveryPolicy.Decide(attempt, _options.MaxDeliveryAttempts, _options.EnableDeadLetter) is not RedisDeliveryAction.DeadLetter) {
            return;
        }

        try {
            var deadLetterStream = RedisTransportTopology.DeadLetterStream(stream, _options.DeadLetterStreamSuffix);
            var fields = RedisTransportWire.CreateDeadLetterFields(envelope, stream, entry.Id, attempt, error);

            await database.StreamAddAsync(deadLetterStream, fields).ConfigureAwait(false);
            await AcknowledgeAsync(database, stream, group, entry.Id).ConfigureAwait(false);
        }
        catch(Exception deadLetterError) {
            if(_logger is not null) {
                _deadLetterFailed(_logger, stream, deadLetterError);
            }
        }
    }

    private async Task HandleDecodeFailureAsync(
        IDatabase database,
        string stream,
        string group,
        StreamEntry entry,
        int attempt,
        Exception error) {
        if(_logger is not null) {
            _decodeFailed(_logger, entry.Id.ToString(), error);
        }

        if(RedisDeliveryPolicy.Decide(attempt, _options.MaxDeliveryAttempts, _options.EnableDeadLetter) is not RedisDeliveryAction.DeadLetter) {
            return;
        }

        try {
            var deadLetterStream = RedisTransportTopology.DeadLetterStream(stream, _options.DeadLetterStreamSuffix);
            var fields = RedisTransportWire.CreateRawDeadLetterFields(entry, stream, attempt, error);

            await database.StreamAddAsync(deadLetterStream, fields).ConfigureAwait(false);
            await AcknowledgeAsync(database, stream, group, entry.Id).ConfigureAwait(false);
        }
        catch(Exception deadLetterError) {
            if(_logger is not null) {
                _deadLetterFailed(_logger, stream, deadLetterError);
            }
        }
    }

    private async Task<int> GetDeliveryAttemptAsync(
        IDatabase database,
        string stream,
        string group,
        RedisValue entryId) {
        var pending = await database.StreamPendingMessagesAsync(
            stream,
            group,
            1,
            _consumerName,
            entryId,
            entryId).ConfigureAwait(false);

        return pending is { Length: > 0 }
            ? RedisDeliveryPolicy.Attempt(pending[0].DeliveryCount)
            : 1;
    }

    private static async Task AcknowledgeAsync(IDatabase database, string stream, string group, RedisValue entryId) {
        await database.StreamAcknowledgeAsync(stream, group, entryId).ConfigureAwait(false);
    }

    private static async Task EnsureConsumerGroupAsync(
        IDatabase database,
        string stream,
        string group,
        CancellationToken cancellationToken) {
        cancellationToken.ThrowIfCancellationRequested();

        try {
            await database.StreamCreateConsumerGroupAsync(
                stream,
                group,
                // A new group must see messages published before its first consumer connected
                // (first deploy or a new handler). Starting at the tail would silently skip them.
                StreamPosition.Beginning,
                createStream: true).ConfigureAwait(false);
        }
        catch(RedisServerException exception) when(exception.Message.Contains("BUSYGROUP")) {
            // The group already exists; reuse its pending entries and delivery counters.
        }
    }

    private ConfigurationOptions CreateConfiguration() {
        var configuration = ConfigurationOptions.Parse(_options.ConnectionString);
        configuration.AbortOnConnectFail = false;
        configuration.ConnectTimeout = ToMilliseconds(_options.ConnectTimeout);
        configuration.ClientName = StringCompat.IsNullOrWhiteSpace(_options.ClientName)
            ? "Jeninnet.CQRS.Transport.Redis"
            : _options.ClientName;

        if(_options.DefaultDatabase is { } database) {
            configuration.DefaultDatabase = database;
        }

        _options.ConfigureConnection?.Invoke(configuration);

        return configuration;
    }

    private List<RedisSubscription> ResolveSubscriptions() {
        var resolved = new List<RedisSubscription>(_options.Subscriptions.Count);
        var seen = new HashSet<string>(StringComparer.Ordinal);

        foreach(var subscription in _options.Subscriptions) {
            var explicitSubject = subscription.Subject;
            var subject = StringCompat.IsNullOrWhiteSpace(explicitSubject)
                ? _namingConvention.Describe(subscription.MessageType).Topic
                : explicitSubject;

            if(seen.Add($"{subscription.MessageType.FullName}|{subject}")) {
                resolved.Add(new RedisSubscription {
                    MessageType = subscription.MessageType,
                    Subject = subject,
                });
            }
        }

        return resolved;
    }

    private IDatabase GetDatabase() {
        if(!_started || _stopping) {
            throw new InvalidOperationException("The Redis transport is not started. Call StartAsync before publishing.");
        }

        return _database ?? throw new InvalidOperationException("The Redis database is not available.");
    }

    private static int ToMilliseconds(TimeSpan value) =>
        (int)Math.Min(int.MaxValue, Math.Max(1, Math.Ceiling(value.TotalMilliseconds)));

    private static RedisTransportOptions Validate(RedisTransportOptions options) {
        Guard.NotNull(options);
        ValidateConnection(options);
        ValidateTuning(options);

        if(options.EnableDeadLetter && StringCompat.IsNullOrWhiteSpace(options.DeadLetterStreamSuffix)) {
            throw new ArgumentException("DeadLetterStreamSuffix must not be empty when dead-lettering is enabled.", nameof(options));
        }

        if(options.Subscriptions.Any(subscription => subscription.MessageType is null || subscription.MessageType == typeof(object))) {
            throw new ArgumentException("Every Redis subscription must set a concrete MessageType.", nameof(options));
        }

        return options;
    }

    private static void ValidateConnection(RedisTransportOptions options) {
        if(StringCompat.IsNullOrWhiteSpace(options.ConnectionString)) {
            throw new ArgumentException("ConnectionString must not be empty.", nameof(options));
        }

        try {
            _ = ConfigurationOptions.Parse(options.ConnectionString);
        }
        catch(Exception exception) when(exception is ArgumentException or FormatException) {
            throw new ArgumentException("ConnectionString must be a valid StackExchange.Redis configuration.", nameof(options), exception);
        }
    }

    private static void ValidateTuning(RedisTransportOptions options) {
        if(options.ConnectTimeout <= TimeSpan.Zero) {
            throw new ArgumentOutOfRangeException(nameof(options), options.ConnectTimeout, "ConnectTimeout must be greater than zero.");
        }

        if(options.ClaimIdleTime <= TimeSpan.Zero) {
            throw new ArgumentOutOfRangeException(nameof(options), options.ClaimIdleTime, "ClaimIdleTime must be greater than zero.");
        }

        if(options.RecoveryInterval <= TimeSpan.Zero) {
            throw new ArgumentOutOfRangeException(nameof(options), options.RecoveryInterval, "RecoveryInterval must be greater than zero.");
        }

        if(options.ReadDelay <= TimeSpan.Zero) {
            throw new ArgumentOutOfRangeException(nameof(options), options.ReadDelay, "ReadDelay must be greater than zero.");
        }

        if(options.RetryDelay <= TimeSpan.Zero) {
            throw new ArgumentOutOfRangeException(nameof(options), options.RetryDelay, "RetryDelay must be greater than zero.");
        }

        if(options.ReadCount < 1) {
            throw new ArgumentOutOfRangeException(nameof(options), options.ReadCount, "ReadCount must be at least 1.");
        }

        if(options.MaxDeliveryAttempts < 1) {
            throw new ArgumentOutOfRangeException(nameof(options), options.MaxDeliveryAttempts, "MaxDeliveryAttempts must be at least 1.");
        }

        if(options.DefaultDatabase is < 0) {
            throw new ArgumentOutOfRangeException(nameof(options), options.DefaultDatabase, "DefaultDatabase must not be negative.");
        }
    }
}
