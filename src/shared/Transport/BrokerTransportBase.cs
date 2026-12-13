//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//
namespace Jeninnet.CQRS.Transports;

/// <summary>
/// Shared send/publish and disposal surface for broker transports. Start, stop, and the
/// provider-specific produce call remain the responsibility of each adapter.
/// </summary>
public abstract class BrokerTransportBase : IMessageTransport, IAsyncDisposable, IDisposable { // NOSONAR: no unmanaged resources; Dispose delegates to DisposeAsync.
    private readonly object _sync = new();
    private bool _disposed;

    /// <summary>Gets whether the transport has been disposed.</summary>
    protected bool IsDisposed {
        get {
            lock(_sync) {
                return _disposed;
            }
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
        GC.SuppressFinalize(this);
    }

    /// <inheritdoc />
    public void Dispose() {
        DisposeAsync().AsTask().GetAwaiter().GetResult();
        GC.SuppressFinalize(this);
    }

    /// <inheritdoc />
    public abstract Task StartAsync(CancellationToken cancellationToken = default);

    /// <inheritdoc />
    public abstract Task StopAsync(CancellationToken cancellationToken = default);

    /// <summary>Sends or publishes one message through the provider.</summary>
    /// <param name="message">The message payload.</param>
    /// <param name="messageType">The runtime message type.</param>
    /// <param name="options">Optional per-message transport options.</param>
    /// <param name="deliveryMode">Send or publish.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    /// <returns>A task that completes when the broker accepts the message.</returns>
    protected abstract Task ProduceAsync(
        object message,
        Type messageType,
        TransportMessageOptions? options,
        TransportDeliveryMode deliveryMode,
        CancellationToken cancellationToken);
}
