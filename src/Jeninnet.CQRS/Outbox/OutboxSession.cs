//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//
namespace Jeninnet.CQRS.Outbox;

/// <summary>
/// Per-scope outbox transaction participant: queues notifications and command sends while a
/// transaction is in flight, discards them on rollback, and on commit stages each one durably then
/// delivers it. With the transport relay enabled it stages only;
/// <see cref="OutboxRelayWorker{TTransport}"/> delivers through the broker.
/// </summary>
/// <remarks>
/// Publishing after commit is deliberate: writing the outbox row first would make a
/// rolled-back message restart-replayable. The durability window therefore begins at commit; a
/// crash between commit and the durable stage loses that message. Once staged, delivery is
/// at-least-once (consumers must be idempotent). This is not exactly-once messaging.
/// </remarks>
/// <param name="store">The outbox store. Never <see langword="null"/>.</param>
/// <param name="provider">The scoped provider used to execute envelopes. Never <see langword="null"/>.</param>
/// <param name="relayOptions">The transport-relay ownership flag. Never <see langword="null"/>.</param>
public sealed class OutboxSession(IOutboxStore store, IServiceProvider provider, IOptions<OutboxRelayOptions> relayOptions) : ITransactionParticipant {
    private readonly IOutboxStore _store = store ?? throw new ArgumentNullException(nameof(store));
    private readonly IServiceProvider _provider = provider ?? throw new ArgumentNullException(nameof(provider));
    private readonly bool _transportRelay = (relayOptions ?? throw new ArgumentNullException(nameof(relayOptions))).Value.Enabled;
    private readonly Lock _sync = new();
    private readonly List<IDeferredEnvelope> _pending = [];
    private bool _active;

    /// <summary>
    /// Queues <paramref name="envelope"/> when a transaction is active, otherwise stages and
    /// delivers it immediately.
    /// </summary>
    /// <param name="envelope">The notification or command envelope.</param>
    /// <param name="cancellationToken">Cancels the write and delivery.</param>
    public Task StageAsync(IDeferredEnvelope envelope, CancellationToken cancellationToken) {
        Guard.NotNull(envelope);

        lock(_sync) {
            if(_active) {
                _pending.Add(envelope);
                return Task.CompletedTask;
            }
        }

        return StoreAndDeliverAsync(envelope, cancellationToken);
    }

    /// <inheritdoc />
    public Task BeginAsync(CancellationToken cancellationToken) {
        lock(_sync) {
            _pending.Clear();
            _active = true;
        }

        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public async Task CommitAsync(CancellationToken cancellationToken) {
        IDeferredEnvelope[] pending;
        lock(_sync) {
            pending = [.. _pending];
            _pending.Clear();
            _active = false;
        }

        foreach(var envelope in pending) {
            await StoreAndDeliverAsync(envelope, cancellationToken).ConfigureAwait(false);
        }
    }

    /// <inheritdoc />
    public Task RollbackAsync(CancellationToken cancellationToken) {
        lock(_sync) {
            _pending.Clear();
            _active = false;
        }

        return Task.CompletedTask;
    }

    // Stage first, then deliver: a crash after staging is restart-replayable. A delivery failure
    // leaves the entry pending for the dispatcher; the caller is not failed because the
    // transaction itself committed. With the transport relay enabled, staging is the whole job:
    // the worker polls and sends or publishes through the broker.
    private async Task StoreAndDeliverAsync(IDeferredEnvelope envelope, CancellationToken cancellationToken) {
        var key = await _store.StageAsync(envelope, cancellationToken).ConfigureAwait(false);

        if(_transportRelay) {
            return;
        }

        try {
            await envelope.DispatchAsync(_provider, cancellationToken).ConfigureAwait(false);
        }
        catch(OperationCanceledException) when(cancellationToken.IsCancellationRequested) {
            throw;
        }
        catch(Exception) {
            return;
        }

        await _store.CompleteAsync(key, cancellationToken).ConfigureAwait(false);
    }
}
