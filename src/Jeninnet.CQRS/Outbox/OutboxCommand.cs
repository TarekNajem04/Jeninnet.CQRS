//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//
namespace Jeninnet.CQRS.Outbox;

/// <summary>
/// A void command staged in the transactional outbox for broker send or publish.
/// Implements <see cref="IDeferredEnvelope"/> so the existing store, lease, retry, dead-letter,
/// and dispatching seams are reused without a second messaging engine.
/// </summary>
/// <remarks>
/// Delivery is at-least-once. The row is staged from the transaction participant after the
/// business transaction commits; a crash between the business commit and the durable stage can
/// lose that row. Once staged, a restart or lease expiry redelivers it, so consumers must be
/// idempotent. This is not an exactly-once protocol; see the exactly-once boundary decision.
/// </remarks>
/// <typeparam name="TCommand">The void command type.</typeparam>
/// <param name="command">The command instance. Never <see langword="null"/>.</param>
/// <param name="stagedAtUtc">When the command was accepted.</param>
/// <param name="deliveryMode">Send or publish.</param>
/// <param name="version">The message schema version; defaults to 1.</param>
/// <param name="tenantId">The tenant that staged the command, or <see langword="null"/>.</param>
public sealed class OutboxCommand<TCommand>(
    TCommand command,
    DateTimeOffset stagedAtUtc,
    TransportDeliveryMode deliveryMode = TransportDeliveryMode.Send,
    int version = 1,
    string? tenantId = null) : IDeferredEnvelope, ITraceContextCarrier, IOutboxDelivery
    where TCommand : ICommand {
    /// <summary>Gets the command instance.</summary>
    public TCommand Command { get; } = command ?? throw new ArgumentNullException(nameof(command));

    /// <inheritdoc />
    object IDeferredEnvelope.Command => Command;

    /// <inheritdoc />
    public DateTimeOffset DueUtc { get; } = stagedAtUtc;

    /// <inheritdoc />
    public DateTimeOffset? ExpiresAtUtc => null;

    /// <inheritdoc />
    public int Version { get; } = version < 1 ? 1 : version;

    /// <inheritdoc />
    public string? TenantId { get; } = tenantId;

    /// <inheritdoc />
    public string? TraceContext { get; init; }

    /// <inheritdoc />
    public TransportDeliveryMode DeliveryMode { get; } = deliveryMode;

    /// <inheritdoc />
    public IDeferredEnvelope WithTenant(string? tenantId) =>
        new OutboxCommand<TCommand>(Command, DueUtc, DeliveryMode, Version, tenantId) { TraceContext = TraceContext };

    /// <inheritdoc />
    public IDeferredEnvelope WithTraceContext(string? traceContext) =>
        new OutboxCommand<TCommand>(Command, DueUtc, DeliveryMode, Version, TenantId) { TraceContext = traceContext };

    /// <inheritdoc />
    public async Task DispatchAsync(IServiceProvider services, CancellationToken cancellationToken) {
        Guard.NotNull(services);

        var tracing = services.GetService<ITransportTracing>();
        using var activity = tracing?.StartConsume(typeof(TCommand).FullName ?? typeof(TCommand).Name, TraceContext);

        var transport = services.GetRequiredService<IMessageTransport>();
        var options = new TransportMessageOptions {
            TenantId = TenantId,
            MessageVersion = Version,
            TraceContext = TraceContext,
        };

        if(DeliveryMode is TransportDeliveryMode.Send) {
            await transport.SendAsync(Command, typeof(TCommand), options, cancellationToken).ConfigureAwait(false);
        } else {
            await transport.PublishAsync(Command, typeof(TCommand), options, cancellationToken).ConfigureAwait(false);
        }
    }
}
