//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//
namespace Jeninnet.CQRS.Transport.Grpc;

/// <summary>Tracks active server-streaming subscribers and routes unary sends/publishes to them.</summary>
internal sealed class GrpcSubscriptionRegistry {
    private readonly ConcurrentDictionary<string, ConcurrentDictionary<string, GrpcSubscriber>> _subscriptions = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, int> _roundRobin = new(StringComparer.Ordinal);

    /// <summary>Returns the routing key for a message type and subject.</summary>
    public static string Key(string messageType, string subject) => $"{messageType}|{subject}";

    /// <summary>Registers one subscriber stream.</summary>
    public GrpcSubscriber Register(string key, string subscriberId, IServerStreamWriter<TransportMessage> stream) {
        Guard.NotNullOrWhiteSpace(key);
        Guard.NotNullOrWhiteSpace(subscriberId);
        Guard.NotNull(stream);

        var subscribers = _subscriptions.GetOrAdd(
            key,
            static _ => new ConcurrentDictionary<string, GrpcSubscriber>(StringComparer.Ordinal));
        var subscriber = new GrpcSubscriber(subscriberId, stream);

        if(subscribers.TryRemove(subscriberId, out var previous)) {
            previous.Dispose();
        }

        subscribers[subscriberId] = subscriber;

        return subscriber;
    }

    /// <summary>Removes one subscriber stream.</summary>
    public void Unregister(string key, GrpcSubscriber subscriber) {
        Guard.NotNullOrWhiteSpace(key);
        Guard.NotNull(subscriber);

        if(_subscriptions.TryGetValue(key, out var subscribers) &&
           subscribers.TryRemove(new KeyValuePair<string, GrpcSubscriber>(subscriber.SubscriberId, subscriber))) {
            subscriber.Dispose();
        }
    }

    /// <summary>Fans one message out to every subscriber. Returns the number of successful writes.</summary>
    public async Task<int> PublishAsync(string key, TransportRequest request, CancellationToken cancellationToken) {
        Guard.NotNullOrWhiteSpace(key);
        Guard.NotNull(request);

        if(!_subscriptions.TryGetValue(key, out var subscribers) || subscribers.IsEmpty) {
            return 0;
        }

        var snapshot = subscribers.Values.ToArray();
        var writes = new Task<bool>[snapshot.Length];

        for(var index = 0; index < snapshot.Length; index++) {
            writes[index] = snapshot[index].TryWriteAsync(request, cancellationToken);
        }

        var results = await Task.WhenAll(writes).ConfigureAwait(false);
        var delivered = 0;

        for(var index = 0; index < snapshot.Length; index++) {
            if(results[index]) {
                delivered++;
            } else if(!cancellationToken.IsCancellationRequested &&
                      subscribers.TryRemove(new KeyValuePair<string, GrpcSubscriber>(snapshot[index].SubscriberId, snapshot[index]))) {
                snapshot[index].Dispose();
            }
        }

        return delivered;
    }

    /// <summary>Sends one message to one subscriber using round-robin selection.</summary>
    public async Task<bool> SendAsync(string key, TransportRequest request, CancellationToken cancellationToken) {
        Guard.NotNullOrWhiteSpace(key);
        Guard.NotNull(request);

        if(!_subscriptions.TryGetValue(key, out var subscribers) || subscribers.IsEmpty) {
            return false;
        }

        var snapshot = subscribers.Values.ToArray();
        var start = _roundRobin.AddOrUpdate(key, 0, static (_, value) => value + 1) % snapshot.Length;

        for(var offset = 0; offset < snapshot.Length; offset++) {
            var subscriber = snapshot[(start + offset) % snapshot.Length];

            if(await subscriber.TryWriteAsync(request, cancellationToken).ConfigureAwait(false)) {
                return true;
            }

            if(!cancellationToken.IsCancellationRequested &&
               subscribers.TryRemove(new KeyValuePair<string, GrpcSubscriber>(subscriber.SubscriberId, subscriber))) {
                subscriber.Dispose();
            }
        }

        return false;
    }
}

/// <summary>One active server-streaming subscriber.</summary>
internal sealed class GrpcSubscriber : IDisposable {
    private readonly IServerStreamWriter<TransportMessage> _stream;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private int _disposed;

    public GrpcSubscriber(string subscriberId, IServerStreamWriter<TransportMessage> stream) {
        SubscriberId = subscriberId ?? throw new ArgumentNullException(nameof(subscriberId));
        _stream = stream ?? throw new ArgumentNullException(nameof(stream));
    }

    public string SubscriberId { get; }

    public async Task<bool> TryWriteAsync(TransportRequest request, CancellationToken cancellationToken) {
        Guard.NotNull(request);

        return await TryWriteAsync(new TransportMessage { Envelope = request }, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public void Dispose() {
        if(Interlocked.Exchange(ref _disposed, 1) == 0) {
            _gate.Dispose();
        }
    }

    public Task<bool> TryWriteAckAsync(CancellationToken cancellationToken) =>
        TryWriteAsync(new TransportMessage { Subscribed = true }, cancellationToken);

    private async Task<bool> TryWriteAsync(TransportMessage message, CancellationToken cancellationToken) {
        if(Volatile.Read(ref _disposed) != 0) {
            return false;
        }

        try {
            await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        }
        catch(OperationCanceledException) {
            return false;
        }
        catch(ObjectDisposedException) {
            return false;
        }

        try {
            await _stream.WriteAsync(message, cancellationToken).ConfigureAwait(false);

            return true;
        }
        catch(ObjectDisposedException) {
            return false;
        }
        catch(Exception) {
            return false;
        }
        finally {
            if(Volatile.Read(ref _disposed) == 0) {
                _gate.Release();
            }
        }
    }
}
