//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//
#pragma warning disable RCS1261 // netstandard2.0 data providers expose synchronous disposal only.
using System.Data.Common;
using System.Text.Json;
using Jeninnet.CQRS.DeadLetters;
using Jeninnet.CQRS.DeferredDelivery;
using Jeninnet.CQRS.Serialization;
using Jeninnet.CQRS.Transports;

namespace Jeninnet.CQRS.Transport.Sql;

/// <summary>
/// Shared SQL queue transport: one table, one queue name per registered handler, row leases,
/// visibility timeout, retry, poison/dead-letter, and at-least-once delivery. Provider packages
/// supply the connection factory, identifier quoting, schema, and the atomic lease statement.
/// </summary>
internal sealed class SqlQueueTransport : IMessageTransport, IAsyncDisposable, IDisposable {
    private static readonly JsonSerializerOptions _headerJson = new() {
        PropertyNamingPolicy = null,
    };
    private const string QueueNameParameter = "@QueueName";

    private readonly SqlTransportSettings _settings;
    private readonly SqlQueueDialect _dialect;
    private readonly IMessageTransportHandler[] _handlers;
    private readonly IDeadLetterStore _deadLetters;
    private readonly ReceiveFilterPipeline? _receivePipeline;
    private readonly MessageObserverInvoker? _observers;
    private readonly ITransportFaultInjector? _faults;
    private readonly TransportEnvelopeBuilder _envelopes;
    private readonly Lock _sync = new();

    private CancellationTokenSource? _lifetime;
    private Task[] _loops = [];
    private volatile bool _started;
    private volatile bool _stopping;
    private bool _disposed;

    [System.Diagnostics.CodeAnalysis.SuppressMessage(
        "Major Code Smell",
        "S107:Methods should not have too many parameters",
        Justification = "Internal provider-neutral constructor mirrors the public transport constructors.")]
    public SqlQueueTransport(
        SqlTransportSettings settings,
        SqlQueueDialect dialect,
        IMessageSerializer serializer,
        IEnumerable<IMessageTransportHandler> handlers,
        TransportNamingConvention namingConvention,
        IDeadLetterStore deadLetters,
        ReceiveFilterPipeline? receivePipeline = null,
        MessageObserverInvoker? observers = null,
        ITransportFaultInjector? faults = null) {
        _settings = settings ?? throw new ArgumentNullException(nameof(settings));
        _dialect = dialect ?? throw new ArgumentNullException(nameof(dialect));
        _handlers = handlers?.ToArray() ?? [];
        _deadLetters = deadLetters ?? throw new ArgumentNullException(nameof(deadLetters));
        _receivePipeline = receivePipeline;
        _observers = observers;
        _faults = faults;
        _envelopes = TransportEnvelopeBuilders.ForBroker(
            serializer ?? throw new ArgumentNullException(nameof(serializer)),
            (namingConvention ?? throw new ArgumentNullException(nameof(namingConvention))).Describe);
    }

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
            if(_settings.EnsureSchema) {
                await EnsureSchemaAsync(cancellationToken).ConfigureAwait(false);
            }

            for(var index = 0; index < _handlers.Length; index++) {
                var handlerIndex = index;
                var handler = _handlers[index];
                loops.Add(Task.Run(() => ReceiveLoopAsync(handlerIndex, handler, lifetime.Token), CancellationToken.None));
            }

            lock(_sync) {
                if(_stopping) {
                    throw new OperationCanceledException("The SQL transport stopped while starting.");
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

        lifetime?.Cancel(); // NOSONAR: The synchronous API is intentional for netstandard2.0 compatibility.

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

    public Task SendAsync(object message, Type messageType, TransportMessageOptions? options = null, CancellationToken cancellationToken = default) {
        EnsureStarted();
        var envelope = _envelopes.Create(message, messageType, options, TransportDeliveryMode.Send);

        return TransportOperation.SendAsync(
            _observers,
            message,
            messageType,
            envelope,
            ct => EnqueueAsync([QueueName(0)], envelope, ct),
            cancellationToken);
    }

    public Task PublishAsync(object message, Type messageType, TransportMessageOptions? options = null, CancellationToken cancellationToken = default) {
        EnsureStarted();
        var envelope = _envelopes.Create(message, messageType, options, TransportDeliveryMode.Publish);
        var queues = _handlers.Length == 0
            ? new[] { QueueName(0) }
            : Enumerable.Range(0, _handlers.Length).Select(QueueName).ToArray();

        return TransportOperation.PublishAsync(
            _observers,
            message,
            messageType,
            envelope,
            ct => EnqueueAsync(queues, envelope, ct),
            cancellationToken);
    }

    public async ValueTask DisposeAsync() {
        lock(_sync) {
            if(_disposed) {
                return;
            }

            _disposed = true;
        }

        await StopAsync(CancellationToken.None).ConfigureAwait(false);
    }

    public void Dispose() =>
        DisposeAsync().AsTask().GetAwaiter().GetResult();

    private string QueueName(int handlerIndex) =>
        $"{_settings.QueuePrefix}.{handlerIndex}";

    private async Task EnsureSchemaAsync(CancellationToken cancellationToken) {
        using var connection = _settings.ConnectionFactory();
        await connection.OpenAsync(cancellationToken).ConfigureAwait(false);
#if NET8_0_OR_GREATER
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
#else
        using var transaction = connection.BeginTransaction();
#endif

        using(var lockCommand = connection.CreateCommand()) {
            lockCommand.CommandText = _dialect.SchemaLockSql;
            lockCommand.CommandTimeout = _settings.CommandTimeoutSeconds;
            lockCommand.Transaction = transaction;
            AddParameter(lockCommand, "@SchemaLock", $"{_settings.SchemaName}.{_settings.TableName}");
            await lockCommand.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
        }

        foreach(var statement in _dialect.SchemaStatements(_settings)) {
            using var command = connection.CreateCommand();
            command.CommandText = statement;
            command.CommandTimeout = _settings.CommandTimeoutSeconds;
            command.Transaction = transaction;
            await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
        }

#if NET8_0_OR_GREATER
        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
#else
        transaction.Commit();
#endif
    }

    private async Task EnqueueAsync(IReadOnlyList<string> queueNames, TransportEnvelope envelope, CancellationToken cancellationToken) {
        using var connection = _settings.ConnectionFactory();
        await connection.OpenAsync(cancellationToken).ConfigureAwait(false);

        foreach(var queueName in queueNames) {
            using var command = connection.CreateCommand();
            command.CommandText = _dialect.InsertSql(_settings);
            command.CommandTimeout = _settings.CommandTimeoutSeconds;

            AddParameter(command, QueueNameParameter, queueName);
            AddParameter(command, "@MessageId", envelope.MessageId);
            AddParameter(command, "@MessageType", envelope.MessageType);
            AddParameter(command, "@ContentType", envelope.ContentType);
            AddParameter(command, "@Payload", envelope.Payload.ToArray());
            AddParameter(command, "@CorrelationId", envelope.CorrelationId);
            AddParameter(command, "@CausationId", envelope.CausationId);
            AddParameter(command, "@TenantId", envelope.TenantId);
            AddParameter(command, "@PartitionKey", envelope.PartitionKey);
            AddParameter(command, "@HeadersJson", JsonSerializer.Serialize(envelope.Headers, _headerJson));
            AddParameter(command, "@MessageVersion", envelope.MessageVersion);
            AddParameter(command, "@EnqueuedAtUtc", ToUnixMilliseconds(envelope.Timestamp));
            AddParameter(command, "@AvailableAtUtc", ToUnixMilliseconds(DateTimeOffset.UtcNow));
            AddParameter(command, "@DeliveryCount", 0);
            AddParameter(command, "@DeliveryMode", (int)envelope.DeliveryMode);

            await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
        }
    }

    private async Task ReceiveLoopAsync(int handlerIndex, IMessageTransportHandler handler, CancellationToken cancellationToken) {
        var queueName = QueueName(handlerIndex);

        while(!cancellationToken.IsCancellationRequested) {
            try {
                using var connection = _settings.ConnectionFactory();
                await connection.OpenAsync(cancellationToken).ConfigureAwait(false);
                await DrainConnectionAsync(connection, queueName, handler, cancellationToken).ConfigureAwait(false);
            }
            catch(OperationCanceledException) when(cancellationToken.IsCancellationRequested) {
                return;
            }
            catch(DbException) {
                await DelayAsync(cancellationToken).ConfigureAwait(false);
            }
            catch(InvalidOperationException) {
                await DelayAsync(cancellationToken).ConfigureAwait(false);
            }
        }
    }

    private async Task DrainConnectionAsync(DbConnection connection, string queueName, IMessageTransportHandler handler, CancellationToken cancellationToken) {
        while(!cancellationToken.IsCancellationRequested) {
            var now = DateTimeOffset.UtcNow;
            var lockToken = Guid.NewGuid().ToString("N");
            var messages = await _dialect.LeaseAsync(
                connection,
                _settings,
                queueName,
                lockToken,
                now,
                cancellationToken).ConfigureAwait(false);

            if(messages.Count == 0) {
                await Task.Delay(_settings.PollInterval, cancellationToken).ConfigureAwait(false);

                continue;
            }

            // Keep every leased row alive while the (sequential) handlers run. Without this a
            // handler longer than VisibilityTimeout lets another consumer re-lease the row and
            // process it twice.
            using var renewal = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            var renewals = new Task[messages.Count];

            for(var index = 0; index < messages.Count; index++) {
                renewals[index] = RenewLeaseAsync(messages[index], renewal.Token);
            }

            try {
                foreach(var message in messages) {
                    await ProcessAsync(connection, message, handler, cancellationToken).ConfigureAwait(false);
                }
            }
            finally {
#if NET8_0_OR_GREATER
                await renewal.CancelAsync().ConfigureAwait(false);
#else
                renewal.Cancel();
#endif

                try {
                    await Task.WhenAll(renewals).ConfigureAwait(false);
                }
                catch(OperationCanceledException) {
                    // Expected when the handlers finished before the next renewal tick.
                }
            }
        }
    }

    private async Task RenewLeaseAsync(SqlLeasedMessage message, CancellationToken cancellationToken) {
        var interval = _settings.VisibilityTimeout <= TimeSpan.FromSeconds(2)
            ? TimeSpan.FromSeconds(1)
            : TimeSpan.FromTicks(_settings.VisibilityTimeout.Ticks / 2);

        while(!cancellationToken.IsCancellationRequested) {
            try {
                await Task.Delay(interval, cancellationToken).ConfigureAwait(false);

                using var connection = _settings.ConnectionFactory();
                await connection.OpenAsync(cancellationToken).ConfigureAwait(false);
                using var command = connection.CreateCommand();
                command.CommandText = _dialect.RenewSql(_settings);
                command.CommandTimeout = _settings.CommandTimeoutSeconds;
                AddParameter(command, "@LockedUntilUtc", DateTimeOffset.UtcNow + _settings.VisibilityTimeout);
                AddParameter(command, "@Sequence", message.Sequence);
                AddParameter(command, QueueNameParameter, message.QueueName);
                AddParameter(command, "@LockToken", message.LockToken);
                await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
            }
            catch(OperationCanceledException) when(cancellationToken.IsCancellationRequested) {
                return;
            }
            catch(DbException) {
                // The next tick retries; a completed row simply matches nothing.
            }
            catch(InvalidOperationException) {
                // A provider may reject a concurrent update; the next tick retries.
            }
        }
    }

    private async Task ProcessAsync(DbConnection connection, SqlLeasedMessage message, IMessageTransportHandler handler, CancellationToken cancellationToken) {
        var envelope = CreateIncomingEnvelope(message);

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
            await HandleDeliveryFailureAsync(connection, message, envelope, exception).ConfigureAwait(false);

            return;
        }

        await TryCompleteAsync(connection, message, cancellationToken).ConfigureAwait(false);
    }

    private async Task HandleDeliveryFailureAsync(DbConnection connection, SqlLeasedMessage message, TransportEnvelope envelope, Exception exception) {
        var now = DateTimeOffset.UtcNow;

        if(message.DeliveryCount < _settings.MaxDeliveryCount) {
            await AbandonAsync(connection, message, now + _settings.RetryDelay, CancellationToken.None).ConfigureAwait(false);

            return;
        }

        var recorded = false;

        try {
            await _deadLetters.RecordAsync(
                new TransportEnvelopeDeadLetter(envelope),
                exception,
                now,
                CancellationToken.None).ConfigureAwait(false);
            recorded = true;
        }
        catch {
            // A failed record must not lose the row; abandon it for another attempt.
        }

        if(recorded) {
            await CompleteAsync(connection, message, CancellationToken.None).ConfigureAwait(false);
        } else {
            await AbandonAsync(connection, message, now + _settings.RetryDelay, CancellationToken.None).ConfigureAwait(false);
        }
    }

    private async Task TryCompleteAsync(DbConnection connection, SqlLeasedMessage message, CancellationToken cancellationToken) {
        // Completion is not part of the handler transaction: a failed delete/complete means the
        // row is redelivered (at-least-once), never that the handler failed or that the message
        // should be dead-lettered.
        try {
            if(_faults?.ShouldFailCompletion(message.MessageId) is true) {
                throw new InvalidOperationException("Injected completion failure.");
            }

            await CompleteAsync(connection, message, cancellationToken).ConfigureAwait(false);
        }
        catch(OperationCanceledException) when(cancellationToken.IsCancellationRequested) {
            throw;
        }
        catch(DbException) {
            // The lease expires and the row is redelivered; the handler already ran.
        }
        catch(InvalidOperationException) {
            // Same as above for providers that reject the command on a closed connection.
        }
    }

    private async Task CompleteAsync(DbConnection connection, SqlLeasedMessage message, CancellationToken cancellationToken) {
        using var command = connection.CreateCommand();
        command.CommandText = _dialect.CompleteSql(_settings);
        command.CommandTimeout = _settings.CommandTimeoutSeconds;
        AddParameter(command, "@Sequence", message.Sequence);
        AddParameter(command, QueueNameParameter, message.QueueName);
        AddParameter(command, "@LockToken", message.LockToken);
        await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
    }

    private async Task AbandonAsync(DbConnection connection, SqlLeasedMessage message, DateTimeOffset availableAtUtc, CancellationToken cancellationToken) {
        using var command = connection.CreateCommand();
        command.CommandText = _dialect.AbandonSql(_settings);
        command.CommandTimeout = _settings.CommandTimeoutSeconds;
        AddParameter(command, "@AvailableAtUtc", ToUnixMilliseconds(availableAtUtc));
        AddParameter(command, "@Sequence", message.Sequence);
        AddParameter(command, QueueNameParameter, message.QueueName);
        AddParameter(command, "@LockToken", message.LockToken);
        await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
    }

    private static TransportEnvelope CreateIncomingEnvelope(SqlLeasedMessage message) {
        var headers = JsonSerializer.Deserialize<Dictionary<string, string>>(message.HeadersJson, _headerJson)
            ?? new Dictionary<string, string>(StringComparer.Ordinal);
        var topology = new TransportTopology(message.QueueName, message.QueueName, message.QueueName, message.QueueName);

        return new TransportEnvelope(
            message.MessageId,
            message.MessageType,
            message.ContentType,
            message.Payload,
            message.CorrelationId,
            message.CausationId,
            message.TenantId,
            message.PartitionKey,
            message.EnqueuedAtUtc,
            headers,
            topology,
            (TransportDeliveryMode)message.DeliveryMode) {
            MessageVersion = message.MessageVersion,
        };
    }

    private static void AddParameter(DbCommand command, string name, object? value) {
        var parameter = command.CreateParameter();
        parameter.ParameterName = name;
        parameter.Value = value ?? DBNull.Value;
        command.Parameters.Add(parameter);
    }

    private static long ToUnixMilliseconds(DateTimeOffset value) =>
        value.ToUnixTimeMilliseconds();

    private async Task DelayAsync(CancellationToken cancellationToken) {
        try {
            await Task.Delay(_settings.PollInterval, cancellationToken).ConfigureAwait(false);
        }
        catch(OperationCanceledException) when(cancellationToken.IsCancellationRequested) {
            // Stop requested.
        }
    }

    private void EnsureStarted() {
        lock(_sync) {
            if(!_started || _stopping) {
                throw new InvalidOperationException("The SQL transport is not started. Call StartAsync before sending or publishing.");
            }
        }
    }
}
