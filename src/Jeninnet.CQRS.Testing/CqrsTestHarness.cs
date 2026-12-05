//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//

using System.Runtime.CompilerServices;
using Jeninnet.CQRS.Observers;
using Jeninnet.CQRS.Recurring;
using Jeninnet.CQRS.Sagas;
using Jeninnet.CQRS.Scheduling;
using Jeninnet.CQRS.Serialization;
using Jeninnet.CQRS.Transports;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Jeninnet.CQRS.Testing;

/// <summary>
/// Options for <see cref="ICqrsTestHarness"/>.
/// </summary>
public sealed class CqrsTestHarnessOptions {
    /// <summary>Gets or sets the overall wait timeout. Default is 5 seconds.</summary>
    public TimeSpan Timeout { get; set; } = TimeSpan.FromSeconds(5);

    /// <summary>Gets or sets the inactivity delay used to detect idle. Default is 100 milliseconds.</summary>
    public TimeSpan IdleDelay { get; set; } = TimeSpan.FromMilliseconds(100);

    /// <summary>Gets or sets the poll interval while waiting. Default is 10 milliseconds.</summary>
    public TimeSpan PollInterval { get; set; } = TimeSpan.FromMilliseconds(10);
}

/// <summary>
/// A recorded outbound, inbound, scheduled, or handled message.
/// </summary>
public sealed class HarnessMessageRecord {
    /// <summary>Initializes a record.</summary>
    /// <param name="message">The message instance.</param>
    /// <param name="messageType">The runtime message type.</param>
    /// <param name="envelope">The canonical envelope, when available.</param>
    /// <param name="timestamp">The observation instant.</param>
    public HarnessMessageRecord(object message, Type messageType, TransportEnvelope? envelope = null, DateTimeOffset timestamp = default) {
        Message = message ?? throw new ArgumentNullException(nameof(message));
        MessageType = messageType ?? throw new ArgumentNullException(nameof(messageType));
        Envelope = envelope;
        Timestamp = timestamp == default ? DateTimeOffset.UtcNow : timestamp;
    }

    /// <summary>Gets the message instance.</summary>
    public object Message { get; }

    /// <summary>Gets the runtime message type.</summary>
    public Type MessageType { get; }

    /// <summary>Gets the transport envelope when available.</summary>
    public TransportEnvelope? Envelope { get; }

    /// <summary>Gets the observation instant.</summary>
    public DateTimeOffset Timestamp { get; }
}

/// <summary>
/// Typed view over <see cref="HarnessMessageRecord"/> instances.
/// </summary>
public sealed class HarnessMessageCollection : IReadOnlyList<HarnessMessageRecord> {
    private readonly IReadOnlyList<HarnessMessageRecord> _items;

    /// <summary>Initializes a collection from the supplied records.</summary>
    /// <param name="items">The records.</param>
    public HarnessMessageCollection(IEnumerable<HarnessMessageRecord> items) {
        Guard.NotNull(items);
        _items = [.. items];
    }

    /// <inheritdoc />
    public int Count => _items.Count;

    /// <inheritdoc />
    public HarnessMessageRecord this[int index] => _items[index];

    /// <summary>Gets every message assignable to <typeparamref name="T"/>.</summary>
    /// <typeparam name="T">The message type.</typeparam>
    /// <returns>The matching message instances.</returns>
    public IReadOnlyList<T> OfType<T>() => [.. _items.Select(static r => r.Message).OfType<T>()];

    /// <summary>Gets the single message assignable to <typeparamref name="T"/>.</summary>
    /// <typeparam name="T">The message type.</typeparam>
    /// <returns>The single matching message.</returns>
    [System.Diagnostics.CodeAnalysis.SuppressMessage(
        "Naming",
        "CA1720:Identifiers should not contain type names",
        Justification = "Single is the test-vocabulary shorthand for a single matching message.")]
    public T Single<T>() => OfType<T>().Single();

    /// <summary>Gets a value indicating whether any message is assignable to <typeparamref name="T"/>.</summary>
    /// <typeparam name="T">The message type.</typeparam>
    /// <returns><see langword="true"/> when a match exists.</returns>
    public bool Any<T>() => _items.Any(static r => r.Message is T);

    /// <inheritdoc />
    public IEnumerator<HarnessMessageRecord> GetEnumerator() => _items.GetEnumerator();

    System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => GetEnumerator();
}

/// <summary>
/// In-memory test harness for CQRS handlers, cascading messages, and local notifications.
/// </summary>
public interface ICqrsTestHarness : IAsyncDisposable {
    /// <summary>Gets the service provider.</summary>
    IServiceProvider Services { get; }

    /// <summary>Gets transport sends.</summary>
    HarnessMessageCollection Sent { get; }

    /// <summary>Gets published notifications.</summary>
    HarnessMessageCollection Published { get; }

    /// <summary>Gets handled commands/queries and transport consumes.</summary>
    HarnessMessageCollection Consumed { get; }

    /// <summary>Gets scheduled messages.</summary>
    HarnessMessageCollection Scheduled { get; }

    /// <summary>Gets observed saga transitions.</summary>
    HarnessMessageCollection Sagas { get; }

    /// <summary>Resolves a service from the host provider.</summary>
    /// <typeparam name="T">The service type.</typeparam>
    /// <returns>The resolved service.</returns>
    T GetRequiredService<T>() where T : notnull;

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
    /// <summary>Registers the CQRS test harness recorder, in-memory transport, and broker decorator.</summary>
    /// <param name="services">The service collection.</param>
    /// <param name="configure">Optional harness options.</param>
    /// <returns>The updated service collection.</returns>
    public static IServiceCollection AddCqrsTestHarness(this IServiceCollection services, Action<CqrsTestHarnessOptions>? configure = null) {
        Guard.NotNull(services);

        var options = new CqrsTestHarnessOptions();
        configure?.Invoke(options);

        services.AddSingleton(options);
        services.TryAddSingleton<HarnessRecorder>();
        services.AddSingleton<ISendObserver>(static sp => sp.GetRequiredService<HarnessRecorder>());
        services.AddSingleton<IPublishObserver>(static sp => sp.GetRequiredService<HarnessRecorder>());
        services.AddSingleton<IConsumeObserver>(static sp => sp.GetRequiredService<HarnessRecorder>());
        services.AddSingleton<ISagaObserver>(static sp => sp.GetRequiredService<HarnessRecorder>());

        services.AddOptions<JsonMessageSerializerOptions>();
        services.TryAddSingleton<IMessageSerializer>(static sp =>
            new JsonMessageSerializer(sp.GetRequiredService<IOptions<JsonMessageSerializerOptions>>()));
        services.TryAddSingleton(new TransportNamingConvention());

        services.RemoveAll<MessageObserverInvoker>();
        services.AddSingleton(static sp => new MessageObserverInvoker(
            sp.GetServices<ISendObserver>(),
            sp.GetServices<IPublishObserver>(),
            sp.GetServices<IConsumeObserver>(),
            sp.GetService<MessageObserverMetrics>(),
            sp.GetService<ILogger<MessageObserverInvoker>>()));

        services.RemoveAll<InMemoryTransport>();
        services.RemoveAll<IMessageTransport>();
        services.AddSingleton<InMemoryTransport>();
        services.AddSingleton<IMessageTransport>(static sp => sp.GetRequiredService<InMemoryTransport>());

        DecorateBroker(services);
        services.TryAddSingleton<ICqrsTestHarness>(static sp => new CqrsTestHarness(sp, ownsProvider: false));
        DecorateScheduler(services);

        return services;
    }

    /// <summary>Builds a test host from the configured services and starts the in-memory transport.</summary>
    /// <param name="services">The service collection.</param>
    /// <returns>The harness.</returns>
    public static async Task<ICqrsTestHarness> BuildCqrsTestHostAsync(this IServiceCollection services) {
        Guard.NotNull(services);
        var provider = services.BuildServiceProvider();
        var transport = provider.GetService<InMemoryTransport>();
        if(transport is not null) {
            await transport.StartAsync().ConfigureAwait(false);
        }

        return new CqrsTestHarness(provider);
    }

    /// <summary>Creates a saga harness that shares the host store and clock.</summary>
    /// <typeparam name="TState">The saga state type.</typeparam>
    /// <typeparam name="TEvent">The primary event type.</typeparam>
    /// <param name="harness">The test harness.</param>
    /// <param name="machine">The saga machine.</param>
    /// <param name="store">An optional store; defaults to the host's <see cref="ISagaStore"/>.</param>
    /// <returns>The saga harness.</returns>
    public static SagaTestHarness<TState, TEvent> CreateSagaHarness<TState, TEvent>(
        this ICqrsTestHarness harness,
        ISaga machine,
        ISagaStore? store = null)
        where TState : class, ISagaState
        where TEvent : class {
        Guard.NotNull(harness);
        Guard.NotNull(machine);

        return new SagaTestHarness<TState, TEvent>(
            machine,
            store ?? harness.Services.GetService<ISagaStore>(),
            harness.Services.GetService<TimeProvider>(),
            harness.Services.GetServices<ISagaObserver>());
    }

    private static void DecorateBroker(IServiceCollection services) {
        var descriptor = services.LastOrDefault(static d => d.ServiceType == typeof(ICqrsBroker));
        if(descriptor is null) {
            services.AddSingleton<CqrsBroker>();
            services.AddSingleton<ICqrsBroker>(static sp => new TestCqrsBroker(sp.GetRequiredService<CqrsBroker>()));
            services.TryAddSingleton<ICommandDispatcher, CommandDispatcher>();
            services.TryAddSingleton<IQueryDispatcher, QueryDispatcher>();
            return;
        }

        services.Remove(descriptor);
        services.AddSingleton<ICqrsBroker>(sp => {
            var inner = (ICqrsBroker)ResolveDescriptor(sp, descriptor);
            return inner is TestCqrsBroker ? inner : new TestCqrsBroker(inner);
        });
    }

    private static void DecorateScheduler(IServiceCollection services) {
        var descriptor = services.LastOrDefault(static d => d.ServiceType == typeof(IMessageScheduler));
        if(descriptor is null) {
            return;
        }

        services.Remove(descriptor);
        services.AddSingleton<IMessageScheduler>(sp => {
            var inner = (IMessageScheduler)ResolveDescriptor(sp, descriptor);
            return inner is RecordingMessageScheduler ? inner : new RecordingMessageScheduler(inner, sp.GetRequiredService<HarnessRecorder>());
        });
    }

    private static object ResolveDescriptor(IServiceProvider provider, ServiceDescriptor descriptor) {
        if(descriptor.ImplementationInstance is not null) {
            return descriptor.ImplementationInstance;
        }

        if(descriptor.ImplementationFactory is not null) {
            return descriptor.ImplementationFactory(provider);
        }

        if(descriptor.ImplementationType is not null) {
            return ActivatorUtilities.CreateInstance(provider, descriptor.ImplementationType);
        }

        throw new InvalidOperationException($"Unable to resolve service '{descriptor.ServiceType.FullName}'.");
    }
}

internal sealed class HarnessRecorder : ISendObserver, IPublishObserver, IConsumeObserver, ISagaObserver {
    private readonly object _gate = new();
    private readonly List<HarnessMessageRecord> _sent = [];
    private readonly List<HarnessMessageRecord> _published = [];
    private readonly List<HarnessMessageRecord> _consumed = [];
    private readonly List<HarnessMessageRecord> _scheduled = [];
    private readonly List<HarnessMessageRecord> _sagas = [];
    private int _inflight;
    private DateTimeOffset _lastActivity = DateTimeOffset.UtcNow;

    public IReadOnlyList<HarnessMessageRecord> Sent { get { lock(_gate) return _sent.ToArray(); } }
    public IReadOnlyList<HarnessMessageRecord> Published { get { lock(_gate) return _published.ToArray(); } }
    public IReadOnlyList<HarnessMessageRecord> Consumed { get { lock(_gate) return _consumed.ToArray(); } }
    public IReadOnlyList<HarnessMessageRecord> Scheduled { get { lock(_gate) return _scheduled.ToArray(); } }
    public IReadOnlyList<HarnessMessageRecord> Sagas { get { lock(_gate) return _sagas.ToArray(); } }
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

    public void RecordScheduled(object message, Type messageType, DateTimeOffset timestamp) {
        lock(_gate) {
            _scheduled.Add(new HarnessMessageRecord(message, messageType, timestamp: timestamp));
            _lastActivity = timestamp;
        }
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
            var type = context.Envelope.MessageType is null
                ? typeof(object)
                : Type.GetType(context.Envelope.MessageType, throwOnError: false) ?? typeof(object);
            _consumed.Add(new HarnessMessageRecord(new object(), type, context.Envelope));
            _lastActivity = DateTimeOffset.UtcNow;
        }
        End();
        return Task.CompletedTask;
    }

    public Task OnConsumeFaultAsync(ConsumeObservationContext context, Exception error, CancellationToken cancellationToken = default) {
        End();
        return Task.CompletedTask;
    }

    public Task OnSagaEventAsync(SagaObservationContext context, CancellationToken cancellationToken = default) {
        MarkActivity();
        return Task.CompletedTask;
    }

    public Task OnSagaTransitionAsync(SagaObservationContext context, CancellationToken cancellationToken = default) {
        Guard.NotNull(context);
        lock(_gate) {
            _sagas.Add(new HarnessMessageRecord(context, context.MessageType));
            _lastActivity = DateTimeOffset.UtcNow;
        }
        return Task.CompletedTask;
    }

    public Task OnSagaFaultAsync(SagaObservationContext context, Exception error, CancellationToken cancellationToken = default) {
        Guard.NotNull(context);
        lock(_gate) {
            _sagas.Add(new HarnessMessageRecord(context, context.MessageType));
            _lastActivity = DateTimeOffset.UtcNow;
        }
        return Task.CompletedTask;
    }
}

internal sealed class RecordingMessageScheduler(IMessageScheduler inner, HarnessRecorder recorder) : IMessageScheduler {
    private readonly IMessageScheduler _inner = inner ?? throw new ArgumentNullException(nameof(inner));
    private readonly HarnessRecorder _recorder = recorder ?? throw new ArgumentNullException(nameof(recorder));

    public async Task<string> ScheduleAsync<TMessage>(TMessage message, TimeSpan delay, ScheduledMessageOptions? options = null, CancellationToken cancellationToken = default) {
        Guard.NotNull(message);
        var key = await _inner.ScheduleAsync(message, delay, options, cancellationToken).ConfigureAwait(false);
        _recorder.RecordScheduled(message, typeof(TMessage), DateTimeOffset.UtcNow + delay);
        return key;
    }

    public async Task<string> ScheduleAtAsync<TMessage>(TMessage message, DateTimeOffset dueUtc, ScheduledMessageOptions? options = null, CancellationToken cancellationToken = default) {
        Guard.NotNull(message);
        var key = await _inner.ScheduleAtAsync(message, dueUtc, options, cancellationToken).ConfigureAwait(false);
        _recorder.RecordScheduled(message, typeof(TMessage), dueUtc);
        return key;
    }

    public async Task<string> ScheduleRecurringAsync<TMessage>(TMessage message, CronExpression cron, string key, ScheduledMessageOptions? options = null, CancellationToken cancellationToken = default) {
        Guard.NotNull(message);
        var scheduleKey = await _inner.ScheduleRecurringAsync(message, cron, key, options, cancellationToken).ConfigureAwait(false);
        _recorder.RecordScheduled(message, typeof(TMessage), DateTimeOffset.UtcNow);
        return scheduleKey;
    }

    public Task<bool> CancelAsync(string key, CancellationToken cancellationToken = default) => _inner.CancelAsync(key, cancellationToken);
}

internal sealed class CqrsTestHarness : ICqrsTestHarness {
    private readonly IServiceProvider _provider;
    private readonly bool _ownsProvider;
    private readonly HarnessRecorder _recorder;
    private readonly CqrsTestHarnessOptions _options;
    private readonly ICqrsBroker _broker;
    private readonly TestCqrsBroker? _recordingBroker;

    public CqrsTestHarness(IServiceProvider provider, bool ownsProvider = true) {
        _provider = provider ?? throw new ArgumentNullException(nameof(provider));
        _ownsProvider = ownsProvider;
        _recorder = provider.GetRequiredService<HarnessRecorder>();
        _options = provider.GetService<CqrsTestHarnessOptions>() ?? new CqrsTestHarnessOptions();
        _broker = provider.GetRequiredService<ICqrsBroker>();
        _recordingBroker = _broker as TestCqrsBroker;
    }

    public IServiceProvider Services => _provider;
    public HarnessMessageCollection Sent => new(_recorder.Sent);
    public HarnessMessageCollection Scheduled => new(_recorder.Scheduled);
    public HarnessMessageCollection Sagas => new(_recorder.Sagas);

    public HarnessMessageCollection Published {
        get {
            var published = new List<object>();
            if(_recordingBroker is not null) {
                published.AddRange(_recordingBroker.PublishedNotifications);
            }
            published.AddRange(_recorder.Published.Select(static r => r.Message));
            return new HarnessMessageCollection(
                published
                    .GroupBy(static message => message, ReferenceComparer.Instance)
                    .Select(static group => group.First())
                    .Select(static message => new HarnessMessageRecord(message, message.GetType())));
        }
    }

    public HarnessMessageCollection Consumed {
        get {
            var consumed = new List<HarnessMessageRecord>();
            if(_recordingBroker is not null) {
                consumed.AddRange(_recordingBroker.DispatchedCommands.Select(static message => new HarnessMessageRecord(message, message.GetType())));
                consumed.AddRange(_recordingBroker.DispatchedQueries.Select(static message => new HarnessMessageRecord(message, message.GetType())));
            }
            consumed.AddRange(_recorder.Consumed);
            return new HarnessMessageCollection(consumed);
        }
    }

    public T GetRequiredService<T>() where T : notnull => _provider.GetRequiredService<T>();

    public Task<TResult> InvokeAsync<TCommand, TResult>(TCommand command, CancellationToken cancellationToken = default) where TCommand : ICommand<TResult> {
        return _broker.DispatchAsync<TCommand, TResult>(command, cancellationToken);
    }

    public Task InvokeAsync<TCommand>(TCommand command, CancellationToken cancellationToken = default) where TCommand : ICommand {
        return _broker.DispatchAsync(command, cancellationToken);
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

    public Task PublishAsync<TNotification>(TNotification notification, CancellationToken cancellationToken = default) where TNotification : INotification {
        return _broker.PublishAsync(notification, cancellationToken);
    }

    public async Task PublishAndWaitAsync<TNotification>(TNotification notification, CancellationToken cancellationToken = default) where TNotification : INotification {
        await PublishAsync(notification, cancellationToken).ConfigureAwait(false);
        await WaitForIdleAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task WaitForIdleAsync(CancellationToken cancellationToken = default) {
        var timeout = _options.Timeout;
        var idleDelay = _options.IdleDelay;
        var pollInterval = _options.PollInterval;
        var start = DateTimeOffset.UtcNow;
        DateTimeOffset? idleSince = null;

        while(true) {
            cancellationToken.ThrowIfCancellationRequested();

            var pending = _recorder.Inflight + (_recordingBroker?.Inflight ?? 0);
            if(pending == 0) {
                idleSince ??= DateTimeOffset.UtcNow;
                if(DateTimeOffset.UtcNow - idleSince.Value >= idleDelay) {
                    return;
                }
            } else {
                idleSince = null;
            }

            if(DateTimeOffset.UtcNow - start > timeout) {
                throw new TimeoutException(BuildTimeoutReport(pending));
            }

            await Task.Delay(pollInterval, cancellationToken).ConfigureAwait(false);
        }
    }

    private string BuildTimeoutReport(int pending) {
        var lastActivity = _recordingBroker?.LastActivity ?? _recorder.LastActivity;
        var sent = string.Join(", ", Sent.Select(static r => r.MessageType.Name).Distinct());
        var published = string.Join(", ", Published.Select(static r => r.MessageType.Name).Distinct());
        var consumed = string.Join(", ", Consumed.Select(static r => r.MessageType.Name).Distinct());

        return $"CQRS test harness timed out after {_options.Timeout}. Pending={pending}. LastActivity={lastActivity:O}. Sent=[{sent}]. Published=[{published}]. Consumed=[{consumed}].";
    }

    public ValueTask DisposeAsync() {
        if(_ownsProvider && _provider is IAsyncDisposable disposable) {
            return disposable.DisposeAsync();
        }

        return default;
    }

    private sealed class ReferenceComparer : IEqualityComparer<object> {
        public static readonly ReferenceComparer Instance = new();

        public new bool Equals(object? x, object? y) => ReferenceEquals(x, y);

        public int GetHashCode(object obj) => RuntimeHelpers.GetHashCode(obj);
    }
}
