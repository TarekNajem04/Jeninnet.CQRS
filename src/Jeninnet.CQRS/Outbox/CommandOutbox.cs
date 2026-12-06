//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//
namespace Jeninnet.CQRS.Outbox;

/// <summary>
/// Stages void commands in the transactional outbox so they are sent or published after the
/// surrounding business transaction commits. Inside a transaction the row is queued and staged
/// on commit; a rollback discards it. Outside a transaction it is staged and delivered
/// immediately through the shared outbox path.
/// </summary>
/// <remarks>
/// Delivery is at-least-once. The durable row is staged after the business transaction commits, so
/// a crash between commit and staging can lose it; once staged, a restart or lease expiry
/// redelivers it. Consumers must be idempotent. This API does not stage result commands because a
/// durable broker send cannot return a response, and it does not promise exactly-once delivery.
/// </remarks>
public interface ICommandOutbox {
    /// <summary>
    /// Stages <paramref name="command"/> for delivery after commit. The command must be a void
    /// <see cref="ICommand"/>; result commands are intentionally unsupported.
    /// </summary>
    /// <typeparam name="TCommand">The void command type.</typeparam>
    /// <param name="command">The command instance.</param>
    /// <param name="options">Optional delivery mode, schema version, and message id.</param>
    /// <param name="cancellationToken">Cancels the staging write.</param>
    Task StageAsync<TCommand>(
        TCommand command,
        OutboxCommandOptions? options = null,
        CancellationToken cancellationToken = default)
        where TCommand : ICommand;
}

/// <summary>
/// Default command-outbox staging over <see cref="OutboxSession"/>. The same scoped session also
/// stages notifications, so one transaction participant owns every post-commit message.
/// </summary>
/// <param name="session">The scoped outbox transaction participant. Never <see langword="null"/>.</param>
/// <param name="clock">The clock used to stamp the row. Never <see langword="null"/>.</param>
/// <param name="tenant">The ambient tenant adapter; <see langword="null"/> without tenancy.</param>
public sealed class CommandOutbox(OutboxSession session, TimeProvider clock, TenantAccessor? tenant = null) : ICommandOutbox {
    private readonly OutboxSession _session = session ?? throw new ArgumentNullException(nameof(session));
    private readonly TimeProvider _clock = clock ?? throw new ArgumentNullException(nameof(clock));
    private readonly TenantAccessor? _tenant = tenant;

    /// <inheritdoc />
    public Task StageAsync<TCommand>(
        TCommand command,
        OutboxCommandOptions? options = null,
        CancellationToken cancellationToken = default)
        where TCommand : ICommand {
        Guard.NotNull(command);

        options ??= new OutboxCommandOptions();

        if(options.MessageVersion < 1) {
            throw new ArgumentOutOfRangeException(nameof(options), options.MessageVersion, "MessageVersion must be at least 1.");
        }

        if(options.DeliveryMode is not TransportDeliveryMode.Send and not TransportDeliveryMode.Publish) {
            throw new ArgumentOutOfRangeException(nameof(options), options.DeliveryMode, "DeliveryMode must be Send or Publish.");
        }

        var envelope = new OutboxCommand<TCommand>(
            command,
            _clock.GetUtcNow(),
            options.DeliveryMode,
            options.MessageVersion,
            _tenant?.Current) {
            TraceContext = TransportTraceContext.Capture(),
        };

        return _session.StageAsync(envelope, cancellationToken);
    }
}
