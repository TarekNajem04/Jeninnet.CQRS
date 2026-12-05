//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//

using Jeninnet.CQRS.Observers;
using Jeninnet.CQRS.Transports;
using Microsoft.Extensions.DependencyInjection;

namespace Jeninnet.CQRS.Testing;

/// <summary>
/// Options for <see cref="ICqrsTestHarness"/>.
/// </summary>
public sealed class CqrsTestHarnessOptions {
    /// <summary>Gets or sets the overall wait timeout. Default is 5 seconds.</summary>
    public TimeSpan Timeout { get; set; } = TimeSpan.FromSeconds(5);

    /// <summary>Gets or sets the inactivity delay used to detect idle. Default is 100 milliseconds.</summary>
    public TimeSpan IdleDelay { get; set; } = TimeSpan.FromMilliseconds(100);
}

/// <summary>
/// A recorded outbound or inbound message.
/// </summary>
public sealed class HarnessMessageRecord {
    /// <summary>Initializes a record.</summary>
    public HarnessMessageRecord(object message, Type messageType, TransportEnvelope? envelope) {
        Message = message ?? throw new ArgumentNullException(nameof(message));
        MessageType = messageType ?? throw new ArgumentNullException(nameof(messageType));
        Envelope = envelope;
    }

    /// <summary>Gets the message instance (or payload placeholder).</summary>
    public object Message { get; }

    /// <summary>Gets the runtime message type.</summary>
    public Type MessageType { get; }

    /// <summary>Gets the transport envelope when available.</summary>
    public TransportEnvelope? Envelope { get; }
}

/// <summary>
/// Minimal in-memory test harness for CQRS handlers.
/// </summary>
public interface ICqrsTestHarness : IAsyncDisposable {
    /// <summary>Gets the service provider.</summary>
    IServiceProvider Services { get; }

    /// <summary>Gets sent messages.</summary>
    IReadOnlyList<HarnessMessageRecord> Sent { get; }

    /// <summary>Gets published messages.</summary>
    IReadOnlyList<HarnessMessageRecord> Published { get; }

    /// <summary>Gets consumed messages.</summary>
    IReadOnlyList<HarnessMessageRecord> Consumed { get; }

    /// <summary>Dispatches a command and returns the response.</summary>
    Task<TResult> InvokeAsync<TCommand, TResult>(TCommand command, CancellationToken cancellationToken = default) where TCommand : ICommand<TResult>;

    /// <summary>Dispatches a command without result.</summary>
    Task InvokeAsync<TCommand>(TCommand command, CancellationToken cancellationToken = default) where TCommand : ICommand;

    /// <summary>Dispatches a command, waits for local activity to become idle, and returns the response.</summary>
    Task<TResult> InvokeAndWaitAsync<TCommand, TResult>(TCommand command, CancellationToken cancellationToken = default) where TCommand : ICommand<TResult>;

    /// <summary>Dispatches a command and waits for local activity to become idle.</summary>
    Task InvokeAndWaitAsync<TCommand>(TCommand command, CancellationToken cancellationToken = default) where TCommand : ICommand;

    /// <summary>Publishes a notification.</summary>
    Task PublishAsync<TNotification>(TNotification notification, CancellationToken cancellationToken = default) where TNotification : INotification;

    /// <summary>Publishes a notification and waits for local activity to become idle.</summary>
    Task PublishAndWaitAsync<TNotification>(TNotification notification, CancellationToken cancellationToken = default) where TNotification : INotification;

    /// <summary>Waits until the harness becomes idle or the configured timeout expires.</summary>
    Task WaitForIdleAsync(CancellationToken cancellationToken = default);
}

/// <summary>
/// Service collection extensions for the test harness.
/// </summary>
public static class CqrsTestHarnessServiceCollectionExtensions {
    /// <summary>Registers the CQRS test harness recorder and in-memory transport.</summary>
    public static IServiceCollection AddCqrsTestHarness(this IServiceCollection services, Action<CqrsTestHarnessOptions>? configure = null) {
        Guard.NotNull(services);

        var options = new CqrsTestHarnessOptions();
        configure?.Invoke(options);

        services.AddSingleton(options);
        services.AddSingleton<HarnessRecorder>();
        services.AddSingleton<ISendObserver>(sp => sp.GetRequiredService<HarnessRecorder>());
        services.AddSingleton<IPublishObserver>(sp => sp.GetRequiredService<HarnessRecorder>());
        services.AddSingleton<IConsumeObserver>(sp => sp.GetRequiredService<HarnessRecorder>());
        services.AddSingleton<InMemoryTransport>();
        services.AddSingleton<IMessageTransport>(sp => sp.GetRequiredService<InMemoryTransport>());
        return services;
    }

    /// <summary>Builds a test host from the configured services.</summary>
    public static Task<ICqrsTestHarness> BuildCqrsTestHostAsync(this IServiceCollection services) {
        Guard.NotNull(services);
        var provider = services.BuildServiceProvider();
        ICqrsTestHarness harness = new CqrsTestHarness(provider);
        return Task.FromResult(harness);
    }
}

internal sealed class HarnessRecorder : ISendObserver, IPublishObserver, IConsumeObserver {
    private readonly object _gate = new();
    private readonly List<HarnessMessageRecord> _sent = [];
    private readonly List<HarnessMessageRecord> _published = [];
    private readonly List<HarnessMessageRecord> _consumed = [];
    private int _inflight;
    private DateTimeOffset _lastActivity = DateTimeOffset.UtcNow;

    public IReadOnlyList<HarnessMessageRecord> Sent { get { lock(_gate) return _sent.ToArray(); } }
    public IReadOnlyList<HarnessMessageRecord> Published { get { lock(_gate) return _published.ToArray(); } }
    public IReadOnlyList<HarnessMessageRecord> Consumed { get { lock(_gate) return _consumed.ToArray(); } }
    public int Inflight => Volatile.Read(ref _inflight);
    public DateTimeOffset LastActivity { get { lock(_gate) return _lastActivity; } }

    public void MarkActivity() {
        lock(_gate) {
            _lastActivity = DateTimeOffset.UtcNow;
        }
    }

    public void Begin() {
        Interlocked.Increment(ref _inflight);
        MarkActivity();
    }

    public void End() {
        Interlocked.Decrement(ref _inflight);
        MarkActivity();
    }

    public Task OnSendingAsync(OutboundObservationContext context, CancellationToken cancellationToken = default) {
        Begin();
        return Task.CompletedTask;
    }

    public Task OnSentAsync(OutboundObservationContext context, CancellationToken cancellationToken = default) {
        Guard.NotNull(context);
        lock(_gate) {
            _sent.Add(new HarnessMessageRecord(context.Message, context.MessageType, context.Envelope));
            _lastActivity = DateTimeOffset.UtcNow;
        }
        End();
        return Task.CompletedTask;
    }

    public Task OnSendFaultAsync(OutboundObservationContext context, Exception error, CancellationToken cancellationToken = default) {
        End();
        return Task.CompletedTask;
    }

    public Task OnPublishingAsync(OutboundObservationContext context, CancellationToken cancellationToken = default) {
        Begin();
        return Task.CompletedTask;
    }

    public Task OnPublishedAsync(OutboundObservationContext context, CancellationToken cancellationToken = default) {
        Guard.NotNull(context);
        lock(_gate) {
            _published.Add(new HarnessMessageRecord(context.Message, context.MessageType, context.Envelope));
            _lastActivity = DateTimeOffset.UtcNow;
        }
        End();
        return Task.CompletedTask;
    }

    public Task OnPublishFaultAsync(OutboundObservationContext context, Exception error, CancellationToken cancellationToken = default) {
        End();
        return Task.CompletedTask;
    }

    public Task OnConsumingAsync(ConsumeObservationContext context, CancellationToken cancellationToken = default) {
        Begin();
        return Task.CompletedTask;
    }

    public Task OnConsumedAsync(ConsumeObservationContext context, CancellationToken cancellationToken = default) {
        Guard.NotNull(context);
        lock(_gate) {
            _consumed.Add(new HarnessMessageRecord(new object(), context.Envelope.MessageType is null ? typeof(object) : Type.GetType(context.Envelope.MessageType) ?? typeof(object), context.Envelope));
            _lastActivity = DateTimeOffset.UtcNow;
        }
        End();
        return Task.CompletedTask;
    }

    public Task OnConsumeFaultAsync(ConsumeObservationContext context, Exception error, CancellationToken cancellationToken = default) {
        End();
        return Task.CompletedTask;
    }
}

internal sealed class CqrsTestHarness : ICqrsTestHarness {
    private readonly ServiceProvider _provider;
    private readonly HarnessRecorder _recorder;
    private readonly CqrsTestHarnessOptions _options;

    public CqrsTestHarness(ServiceProvider provider) {
        _provider = provider ?? throw new ArgumentNullException(nameof(provider));
        _recorder = provider.GetRequiredService<HarnessRecorder>();
        _options = provider.GetService<CqrsTestHarnessOptions>() ?? new CqrsTestHarnessOptions();
    }

    public IServiceProvider Services => _provider;
    public IReadOnlyList<HarnessMessageRecord> Sent => _recorder.Sent;
    public IReadOnlyList<HarnessMessageRecord> Published => _recorder.Published;
    public IReadOnlyList<HarnessMessageRecord> Consumed => _recorder.Consumed;

    public async Task<TResult> InvokeAsync<TCommand, TResult>(TCommand command, CancellationToken cancellationToken = default) where TCommand : ICommand<TResult> {
        var broker = _provider.GetRequiredService<ICqrsBroker>();
        _recorder.Begin();
        try {
            return await broker.DispatchAsync<TCommand, TResult>(command, cancellationToken).ConfigureAwait(false);
        }
        finally {
            _recorder.End();
        }
    }

    public async Task InvokeAsync<TCommand>(TCommand command, CancellationToken cancellationToken = default) where TCommand : ICommand {
        var broker = _provider.GetRequiredService<ICqrsBroker>();
        _recorder.Begin();
        try {
            await broker.DispatchAsync(command, cancellationToken).ConfigureAwait(false);
        }
        finally {
            _recorder.End();
        }
    }

    public async Task<TResult> InvokeAndWaitAsync<TCommand, TResult>(TCommand command, CancellationToken cancellationToken = default) where TCommand : ICommand<TResult> {
        var result = await InvokeAsync<TCommand, TResult>(command, cancellationToken).ConfigureAwait(false);
        await WaitForIdleAsync(cancellationToken).ConfigureAwait(false);
        return result;
    }

    public async Task InvokeAndWaitAsync<TCommand>(TCommand command, CancellationToken cancellationToken = default) where TCommand : ICommand {
        await InvokeAsync(command, cancellationToken).ConfigureAwait(false);
        await WaitForIdleAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task PublishAsync<TNotification>(TNotification notification, CancellationToken cancellationToken = default) where TNotification : INotification {
        var broker = _provider.GetRequiredService<ICqrsBroker>();
        _recorder.Begin();
        try {
            await broker.PublishAsync(notification, cancellationToken).ConfigureAwait(false);
        }
        finally {
            _recorder.End();
        }
    }

    public async Task PublishAndWaitAsync<TNotification>(TNotification notification, CancellationToken cancellationToken = default) where TNotification : INotification {
        await PublishAsync(notification, cancellationToken).ConfigureAwait(false);
        await WaitForIdleAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task WaitForIdleAsync(CancellationToken cancellationToken = default) {
        var timeout = _options.Timeout;
        var idleDelay = _options.IdleDelay;
        var start = DateTimeOffset.UtcNow;
        var idleSince = (DateTimeOffset?)null;

        while(true) {
            cancellationToken.ThrowIfCancellationRequested();

            if(_recorder.Inflight == 0) {
                idleSince ??= DateTimeOffset.UtcNow;
                if(DateTimeOffset.UtcNow - idleSince.Value >= idleDelay) {
                    return;
                }
            } else {
                idleSince = null;
            }

            if(DateTimeOffset.UtcNow - start > timeout) {
                throw new TimeoutException(BuildTimeoutReport());
            }

            await Task.Delay(TimeSpan.FromMilliseconds(25), cancellationToken).ConfigureAwait(false);
        }
    }

    private string BuildTimeoutReport() {
        return $"CQRS test harness timed out after {_options.Timeout}. Pending={_recorder.Inflight}. LastActivity={_recorder.LastActivity:O}. Sent={_recorder.Sent.Count}. Published={_recorder.Published.Count}. Consumed={_recorder.Consumed.Count}.";
    }

    public ValueTask DisposeAsync() => _provider.DisposeAsync();
}
