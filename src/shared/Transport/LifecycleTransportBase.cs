//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//
namespace Jeninnet.CQRS.Transports;

/// <summary>
/// Shared start/stop lifecycle for broker transports that own one lifetime and a set of consumer
/// loops. Provider-specific client creation and disposal remain in the derived transport.
/// </summary>
public abstract class LifecycleTransportBase : BrokerTransportBase {
    private readonly List<Task> _pendingLoops = [];
    private CancellationTokenSource? _lifetime;
    private Task[] _loops = [];
    private bool _started;
    private bool _stopping;
    private bool _stopped = true;

    /// <summary>Gets the synchronization object shared with the derived transport.</summary>
    protected object Sync { get; } = new();

    /// <summary>Gets whether the transport has completed its start sequence.</summary>
    protected bool IsStarted {
        get {
            lock(Sync) {
                return _started;
            }
        }
    }

    /// <summary>Gets whether a stop is in progress.</summary>
    protected bool IsStopping {
        get {
            lock(Sync) {
                return _stopping;
            }
        }
    }

    /// <summary>Gets the current transport lifetime token.</summary>
    protected CancellationToken LifetimeToken {
        get {
            lock(Sync) {
                return _lifetime?.Token ?? CancellationToken.None;
            }
        }
    }

    /// <summary>Registers a consumer loop created during the start sequence.</summary>
    /// <param name="loop">The loop task.</param>
    protected void AddLoop(Task loop) {
        lock(Sync) {
            _pendingLoops.Add(loop);
        }
    }

    /// <summary>Registers one consumer loop per handler using the transport lifetime.</summary>
    /// <param name="handlers">The registered consumer handlers.</param>
    /// <param name="loop">Creates one consumer loop for a handler index.</param>
    protected void AddHandlerLoops(
        IReadOnlyList<IMessageTransportHandler> handlers,
        Func<int, IMessageTransportHandler, CancellationToken, Task> loop) {
        for(var index = 0; index < handlers.Count; index++) {
            var handlerIndex = index;
            var handler = handlers[index];
            AddLoop(Task.Run(() => loop(handlerIndex, handler, LifetimeToken), CancellationToken.None));
        }
    }

    /// <summary>Runs the common start guard and state transition around the provider start.</summary>
    /// <param name="startCore">Creates the provider clients and registers its loops.</param>
    /// <param name="cancellationToken">Cancels the start.</param>
    protected async Task StartLifecycleAsync(Func<CancellationToken, Task> startCore, CancellationToken cancellationToken) {
        CancellationTokenSource lifetime;

        lock(Sync) {
            Guard.NotDisposed(IsDisposed, this);

            if(_started) {
                return;
            }

            _started = true;
            _stopping = false;
            _stopped = false;
            _lifetime = new CancellationTokenSource();
            _pendingLoops.Clear();
            lifetime = _lifetime;
        }

        try {
            using var startLifetime = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, lifetime.Token);
            await startCore(startLifetime.Token).ConfigureAwait(false);

            lock(Sync) {
                if(_stopping) {
                    throw new OperationCanceledException("The transport stopped while starting.");
                }

                _loops = [.. _pendingLoops];
                _pendingLoops.Clear();
            }
        }
        catch {
            lock(Sync) {
                _started = false;
                _stopping = true;
                _stopped = true;
                _lifetime?.Dispose();
                _lifetime = null;
                _loops = [];
                _pendingLoops.Clear();
            }

            throw;
        }
    }

    /// <summary>Runs the common stop sequence and then the provider disposal.</summary>
    /// <param name="disposeCore">Disposes provider clients and connections.</param>
    /// <param name="cancellationToken">Cancels the wait for consumer loops.</param>
    protected async Task StopLifecycleAsync(Func<CancellationToken, ValueTask> disposeCore, CancellationToken cancellationToken) {
        CancellationTokenSource? lifetime;
        Task[] loops;

        lock(Sync) {
            if(_stopped) {
                return;
            }

            _stopped = true;
            _stopping = true;
            _started = false;
            lifetime = _lifetime;
            loops = _loops;
            _lifetime = null;
            _loops = [];
            _pendingLoops.Clear();
        }

        if(lifetime is not null) {
#if NET8_0_OR_GREATER
            await lifetime.CancelAsync().ConfigureAwait(false);
#else
            lifetime.Cancel();
#endif
        }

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
            await disposeCore(cancellationToken).ConfigureAwait(false);
            lifetime?.Dispose();
        }
    }
}
