//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//
namespace Jeninnet.CQRS.Transports;

/// <summary>
/// Test/development <see cref="IMessageTransport"/>: serializes each message into the canonical
/// envelope and delivers it directly to the registered handlers. Send reaches one handler;
/// publish reaches all of them. No broker, no network, no background threads for the default
/// single-message path.
/// </summary>
/// <remarks>
/// <para>
/// With no <see cref="IMessageTransportHandler"/> registered, messages are accepted and dropped,
/// matching a broker with no consumers. Start the transport before publishing; stops make later
/// sends fail instead of silently losing messages.
/// </para>
/// <para>
/// A handler that implements <see cref="IMessageBatchTransportHandler"/> is queued and receives
/// bounded batches on a background pump. Send and publish return after the envelope is queued,
/// not after the batch handler runs. The pump preserves enqueue order, retries only failed items,
/// and records exhausted failures in the optional <see cref="DeadLetters.IDeadLetterStore"/>;
/// queued envelopes are not durable and are abandoned when the transport stops. Register the
/// handler with <c>AddCqrsBatchConsumer</c> or pass a <see cref="BatchTransportHandler"/> adapter
/// directly.
/// </para>
/// </remarks>
/// <param name="serializer">Serializes payloads and supplies the content type.</param>
/// <param name="handlers">Consumer-side handlers; an empty sequence means no local consumers.</param>
/// <param name="namingConvention">Resolves exchange/queue/topic names.</param>
/// <param name="clock">Stamps envelopes; defaults to <see cref="TimeProvider.System"/>.</param>
/// <param name="tenant">The ambient tenant adapter; <see langword="null"/> without tenancy.</param>
/// <param name="receivePipeline">Applies endpoint filters, retry, and consumption timeout; <see langword="null"/> invokes handlers directly.</param>
/// <param name="observers">Send, publish, and consume observers; <see langword="null"/> when observation is not configured.</param>
/// <param name="deadLetters">Receives exhausted batch failures; <see langword="null"/> raises <see cref="BatchItemFaulted"/> instead.</param>
[System.Diagnostics.CodeAnalysis.SuppressMessage(
    "Major Code Smell",
    "S107:Methods should not have too many parameters",
    Justification = "Public DI constructor; the optional services are resolved independently, and an options object would break the constructor contract.")]
public sealed class InMemoryTransport(
    IMessageSerializer serializer,
    IEnumerable<IMessageTransportHandler> handlers,
    TransportNamingConvention namingConvention,
    TimeProvider? clock = null,
    TenantAccessor? tenant = null,
    ReceiveFilterPipeline? receivePipeline = null,
    MessageObserverInvoker? observers = null,
    IDeadLetterStore? deadLetters = null) : IMessageTransport, IAsyncDisposable, IDisposable {
    private readonly IMessageTransportHandler[] _handlers = handlers?.ToArray() ?? [];
    private readonly ReceiveFilterPipeline? _receivePipeline = receivePipeline;
    private readonly MessageObserverInvoker? _observers = observers;
    private readonly TimeProvider _clock = clock ?? TimeProvider.System;
    private readonly Lock _sync = new();
    private readonly TransportEnvelopeBuilder _envelopes = TransportEnvelopeBuilders.ForTenantAware(
        serializer,
        (messageType, _) => namingConvention.Describe(messageType),
        () => tenant?.Current,
        () => (clock ?? TimeProvider.System).GetUtcNow());
    private HandlerRoute[]? _routes;
    private bool _started;
    private bool _disposed;

    /// <summary>
    /// Raised when a batch item has exhausted its retries and the dead-letter store is missing or
    /// could not record it. Subscribe to observe failures instead of losing them in the
    /// non-durable in-memory transport.
    /// </summary>
    public event EventHandler<TransportBatchItemFaultEventArgs>? BatchItemFaulted;

    /// <inheritdoc />
    public async Task SendAsync(object message, Type messageType, TransportMessageOptions? options = null, CancellationToken cancellationToken = default) {
        Guard.NotNull(message);
        Guard.NotNull(messageType);
        cancellationToken.ThrowIfCancellationRequested();
        EnsureStarted();

        var envelope = CreateEnvelope(message, messageType, options, TransportDeliveryMode.Send);

        await TransportOperation.SendAsync(
            _observers,
            message,
            messageType,
            envelope,
            _handlers.Length > 0
                ? ct => DeliverAsync(GetRoutes()[0], envelope, ct)
                : static _ => Task.CompletedTask,
            cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task PublishAsync(object message, Type messageType, TransportMessageOptions? options = null, CancellationToken cancellationToken = default) {
        Guard.NotNull(message);
        Guard.NotNull(messageType);
        cancellationToken.ThrowIfCancellationRequested();
        EnsureStarted();

        var envelope = CreateEnvelope(message, messageType, options, TransportDeliveryMode.Publish);

        await TransportOperation.PublishAsync(
            _observers,
            message,
            messageType,
            envelope,
            async ct => {
                foreach(var route in GetRoutes()) {
                    await DeliverAsync(route, envelope, ct).ConfigureAwait(false);
                }
            },
            cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public Task StartAsync(CancellationToken cancellationToken = default) {
        lock(_sync) {
            Guard.NotDisposed(_disposed, this);

            if(_started) {
                return Task.CompletedTask;
            }

            var routes = GetRoutes();

            foreach(var route in routes) {
                route.Pump?.Start();
            }

            _started = true;
        }

        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public async Task StopAsync(CancellationToken cancellationToken = default) {
        HandlerRoute[] routes;

        lock(_sync) {
            if(!_started) {
                return;
            }

            _started = false;
            routes = _routes ?? [];
        }

        foreach(var route in routes.Where(static route => route.Pump is not null)) {
            await route.Pump!.StopAsync().ConfigureAwait(false);
        }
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

        foreach(var route in _routes ?? []) {
            route.Pump?.Dispose();
        }
    }

    /// <inheritdoc />
    public void Dispose() =>
        DisposeAsync().AsTask().GetAwaiter().GetResult();

    private async Task DeliverAsync(HandlerRoute route, TransportEnvelope envelope, CancellationToken cancellationToken) {
        if(route.Pump is not null) {
            route.Pump.Enqueue(envelope);

            return;
        }

        await HandleAsync(route.Handler, envelope, cancellationToken).ConfigureAwait(false);
    }

    private async Task HandleAsync(IMessageTransportHandler handler, TransportEnvelope envelope, CancellationToken cancellationToken) {
        if(_receivePipeline is null) {
            await handler.HandleAsync(envelope, cancellationToken).ConfigureAwait(false);

            return;
        }

        await _receivePipeline.HandleAsync(handler, envelope, cancellationToken).ConfigureAwait(false);
    }

    private HandlerRoute[] GetRoutes() {
        if(_routes is not null) {
            return _routes;
        }

        var routes = new HandlerRoute[_handlers.Length];

        for(var index = 0; index < _handlers.Length; index++) {
            var handler = _handlers[index];

            if(handler is not IMessageBatchTransportHandler batch) {
                routes[index] = new HandlerRoute(handler, null);

                continue;
            }

            var pump = new InMemoryBatchPump(batch, deadLetters, _clock, OnBatchItemFaulted);
            pump.Validate();
            routes[index] = new HandlerRoute(handler, pump);
        }

        _routes = routes;

        return routes;
    }

    private void OnBatchItemFaulted(TransportBatchItemFaultEventArgs args) =>
        BatchItemFaulted?.Invoke(this, args);

    private TransportEnvelope CreateEnvelope(object message, Type messageType, TransportMessageOptions? options, TransportDeliveryMode deliveryMode) =>
        _envelopes.Create(message, messageType, options, deliveryMode);

    private void EnsureStarted() {
        lock(_sync) {
            if(!_started) {
                throw new InvalidOperationException("The in-memory transport is not started. Call StartAsync before sending or publishing.");
            }
        }
    }

    private readonly record struct HandlerRoute(IMessageTransportHandler Handler, InMemoryBatchPump? Pump);
}
