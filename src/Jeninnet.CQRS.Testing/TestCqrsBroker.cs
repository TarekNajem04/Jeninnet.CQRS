//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//
namespace Jeninnet.CQRS.Testing;

/// <summary>
/// An <see cref="ICqrsBroker"/> decorator that records every dispatched command and query and
/// every published notification, then delegates to the wrapped broker. Construct it explicitly
/// in tests around a real broker: no hidden container magic.
/// </summary>
/// <remarks>
/// Initializes a new recording decorator over the given inner broker.
/// </remarks>
/// <param name="inner">The real broker doing the work. Never <see langword="null"/>.</param>
public sealed class TestCqrsBroker(ICqrsBroker inner) : ICqrsBroker {
    private readonly ICqrsBroker _inner = inner ?? throw new ArgumentNullException(nameof(inner));
    private readonly object _activityGate = new(); // NOSONAR: System.Threading.Lock is unavailable on netstandard2.0/net462; the object lock is the compatible shim.
    private int _inflight;
    private DateTimeOffset _lastActivity = DateTimeOffset.UtcNow;

    /// <summary>Gets the dispatched commands and command results requests, in order.</summary>
    public List<object> DispatchedCommands { get; } = [];

    /// <summary>Gets the dispatched queries, in order.</summary>
    public List<object> DispatchedQueries { get; } = [];

    /// <summary>Gets the published notifications, in order.</summary>
    public List<object> PublishedNotifications { get; } = [];

    /// <summary>Gets the number of in-flight dispatch or publish calls.</summary>
    public int Inflight => Volatile.Read(ref _inflight);

    /// <summary>Gets the last activity instant.</summary>
    public DateTimeOffset LastActivity { get { lock(_activityGate) { return _lastActivity; } } }

    /// <summary>Marks activity and increments the in-flight counter.</summary>
    public void Begin() {
        Interlocked.Increment(ref _inflight);
        MarkActivity();
    }

    /// <summary>Decrements the in-flight counter and marks activity.</summary>
    public void End() {
        Interlocked.Decrement(ref _inflight);
        MarkActivity();
    }

    /// <summary>Marks activity without changing the in-flight counter.</summary>
    public void MarkActivity() {
        lock(_activityGate) {
            _lastActivity = DateTimeOffset.UtcNow;
        }
    }

    /// <inheritdoc />
    public async Task<TResult> DispatchAsync<TCommand, TResult>(TCommand command, CancellationToken cancellationToken = default)
        where TCommand : ICommand<TResult> {
        DispatchedCommands.Add(command);
        Begin();
        try {
            return await _inner.DispatchAsync<TCommand, TResult>(command, cancellationToken).ConfigureAwait(false);
        }
        finally {
            End();
        }
    }

    /// <inheritdoc />
    public async Task DispatchAsync<TCommand>(TCommand command, CancellationToken cancellationToken = default)
        where TCommand : ICommand {
        DispatchedCommands.Add(command);
        Begin();
        try {
            await _inner.DispatchAsync(command, cancellationToken).ConfigureAwait(false);
        }
        finally {
            End();
        }
    }

    /// <inheritdoc />
    async Task<TResult> IQueryDispatcher.DispatchAsync<TQuery, TResult>(TQuery query, CancellationToken cancellationToken) {
        DispatchedQueries.Add(query);
        Begin();
        try {
            return await ((IQueryDispatcher)_inner).DispatchAsync<TQuery, TResult>(query, cancellationToken).ConfigureAwait(false);
        }
        finally {
            End();
        }
    }

    /// <inheritdoc />
    IAsyncEnumerable<TItem> IQueryDispatcher.StreamAsync<TQuery, TItem>(TQuery query, CancellationToken cancellationToken) {
        DispatchedQueries.Add(query);
        return ((IQueryDispatcher)_inner).StreamAsync<TQuery, TItem>(query, cancellationToken);
    }

    /// <inheritdoc />
    public async Task PublishAsync<TNotification>(TNotification notification, CancellationToken cancellationToken = default)
        where TNotification : INotification {
        PublishedNotifications.Add(notification);
        Begin();
        try {
            await _inner.PublishAsync(notification, cancellationToken).ConfigureAwait(false);
        }
        finally {
            End();
        }
    }

    /// <inheritdoc />
    public async Task<BatchDispatchResult<TResult>> DispatchBatchAsync<TCommand, TResult>(
        IReadOnlyList<TCommand> commands,
        BatchDispatchOptions? options = null,
        CancellationToken cancellationToken = default)
        where TCommand : ICommand<TResult> {
        Guard.NotNull(commands);

        foreach(var command in commands) {
            DispatchedCommands.Add(command);
        }

        Begin();
        try {
            return await _inner.DispatchBatchAsync<TCommand, TResult>(commands, options, cancellationToken).ConfigureAwait(false);
        }
        finally {
            End();
        }
    }

    /// <inheritdoc />
    public async Task<BatchDispatchResult<Unit>> DispatchBatchAsync<TCommand>(
        IReadOnlyList<TCommand> commands,
        BatchDispatchOptions? options = null,
        CancellationToken cancellationToken = default)
        where TCommand : ICommand {
        Guard.NotNull(commands);

        foreach(var command in commands) {
            DispatchedCommands.Add(command);
        }

        Begin();
        try {
            return await _inner.DispatchBatchAsync<TCommand>(commands, options, cancellationToken).ConfigureAwait(false);
        }
        finally {
            End();
        }
    }

    /// <inheritdoc />
    public async Task<BatchDispatchResult<TResult>> DispatchQueryBatchAsync<TQuery, TResult>(
        IReadOnlyList<TQuery> queries,
        BatchDispatchOptions? options = null,
        CancellationToken cancellationToken = default)
        where TQuery : IQuery<TResult> {
        Guard.NotNull(queries);

        foreach(var query in queries) {
            DispatchedQueries.Add(query);
        }

        Begin();
        try {
            return await _inner.DispatchQueryBatchAsync<TQuery, TResult>(queries, options, cancellationToken).ConfigureAwait(false);
        }
        finally {
            End();
        }
    }
}
