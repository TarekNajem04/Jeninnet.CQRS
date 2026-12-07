//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//
namespace Jeninnet.CQRS.Testing;

/// <summary>
/// A deterministic <see cref="IMessageTransport"/> decorator for retry, dead-letter, inbox, and
/// ordering tests. It applies a scripted sequence of drops, duplicates, delays, reorders, and
/// simulated acknowledgement failures to an inner transport. It is a test seam and is never
/// registered by production extensions.
/// </summary>
/// <remarks>
/// Actions are consumed in order across both send and publish calls. When the plan is exhausted,
/// calls pass through. Reordered deliveries are buffered until <see cref="FlushAsync"/> is called or
/// the configured window is reached, then released in reverse order.
/// </remarks>
public sealed class FaultInjectingTransport : IMessageTransport {
    private readonly IMessageTransport _inner;
    private readonly FaultInjectionPlan _plan;
    private readonly Func<TimeSpan, CancellationToken, Task> _delay;
    private readonly object _sync = new();
    private readonly Queue<Func<Task>> _reordered = new();
    private int _index;
    private int _delivered;
    private int _dropped;
    private int _duplicated;
    private int _failedAcks;

    /// <summary>Initializes the decorator.</summary>
    /// <param name="inner">The transport that receives passing deliveries.</param>
    /// <param name="plan">The scripted fault sequence.</param>
    /// <param name="delay">Optional delay hook; defaults to <see cref="Task.Delay(TimeSpan, CancellationToken)"/>.</param>
    public FaultInjectingTransport(
        IMessageTransport inner,
        FaultInjectionPlan plan,
        Func<TimeSpan, CancellationToken, Task>? delay = null) {
        _inner = inner ?? throw new ArgumentNullException(nameof(inner));
        _plan = plan ?? throw new ArgumentNullException(nameof(plan));
        _delay = delay ?? Task.Delay;

        if(_plan.Delay < TimeSpan.Zero) {
            throw new ArgumentOutOfRangeException(nameof(plan), _plan.Delay, "The fault-injection delay must not be negative.");
        }

        if(_plan.ReorderWindow < 1) {
            throw new ArgumentOutOfRangeException(nameof(plan), _plan.ReorderWindow, "The reorder window must be at least 1.");
        }
    }

    /// <summary>Gets how many deliveries reached the inner transport.</summary>
    public int Delivered => Volatile.Read(ref _delivered);

    /// <summary>Gets how many calls were dropped without delivery.</summary>
    public int Dropped => Volatile.Read(ref _dropped);

    /// <summary>Gets how many extra deliveries were produced by duplicate actions.</summary>
    public int Duplicated => Volatile.Read(ref _duplicated);

    /// <summary>Gets how many deliveries reported a simulated acknowledgement failure.</summary>
    public int FailedAcks => Volatile.Read(ref _failedAcks);

    /// <inheritdoc />
    public Task SendAsync(object message, Type messageType, TransportMessageOptions? options = null, CancellationToken cancellationToken = default) =>
        ExecuteAsync(() => _inner.SendAsync(message, messageType, options, cancellationToken), cancellationToken);

    /// <inheritdoc />
    public Task PublishAsync(object message, Type messageType, TransportMessageOptions? options = null, CancellationToken cancellationToken = default) =>
        ExecuteAsync(() => _inner.PublishAsync(message, messageType, options, cancellationToken), cancellationToken);

    /// <inheritdoc />
    public Task StartAsync(CancellationToken cancellationToken = default) => _inner.StartAsync(cancellationToken);

    /// <inheritdoc />
    public Task StopAsync(CancellationToken cancellationToken = default) => _inner.StopAsync(cancellationToken);

    /// <summary>
    /// Releases every buffered reorder delivery in reverse order. Safe to call when the buffer is
    /// empty.
    /// </summary>
    /// <param name="cancellationToken">Cancels the release.</param>
    public async Task FlushAsync(CancellationToken cancellationToken = default) {
        Func<Task>[] pending;

        lock(_sync) {
            pending = [.. _reordered];
            _reordered.Clear();
        }

        for(var index = pending.Length - 1; index >= 0; index--) {
            cancellationToken.ThrowIfCancellationRequested();
            await pending[index]().ConfigureAwait(false);
            Interlocked.Increment(ref _delivered);
        }
    }

    private async Task ExecuteAsync(Func<Task> pass, CancellationToken cancellationToken) {
        var action = NextAction();

        switch(action) {
            case FaultInjectionAction.Pass:
                await pass().ConfigureAwait(false);
                Interlocked.Increment(ref _delivered);
                break;

            case FaultInjectionAction.Drop:
                Interlocked.Increment(ref _dropped);
                break;

            case FaultInjectionAction.Duplicate:
                await pass().ConfigureAwait(false);
                await pass().ConfigureAwait(false);
                Interlocked.Increment(ref _delivered);
                Interlocked.Increment(ref _delivered);
                Interlocked.Increment(ref _duplicated);
                break;

            case FaultInjectionAction.Delay:
                await _delay(_plan.Delay, cancellationToken).ConfigureAwait(false);
                await pass().ConfigureAwait(false);
                Interlocked.Increment(ref _delivered);
                break;

            case FaultInjectionAction.Reorder:
                var shouldFlush = false;
                lock(_sync) {
                    _reordered.Enqueue(pass);
                    shouldFlush = _reordered.Count >= _plan.ReorderWindow;
                }

                if(shouldFlush) {
                    await FlushAsync(cancellationToken).ConfigureAwait(false);
                }

                break;

            case FaultInjectionAction.FailAck:
                await pass().ConfigureAwait(false);
                Interlocked.Increment(ref _delivered);
                Interlocked.Increment(ref _failedAcks);
                throw new TransportFaultException(
                    "The simulated broker acknowledgement failed after delivery.",
                    FaultInjectionAction.FailAck);

            default:
                throw new InvalidOperationException($"Unknown fault-injection action '{action}'.");
        }
    }

    private FaultInjectionAction NextAction() {
        lock(_sync) {
            if(_index >= _plan.Actions.Count) {
                return FaultInjectionAction.Pass;
            }

            return _plan.Actions[_index++];
        }
    }
}
