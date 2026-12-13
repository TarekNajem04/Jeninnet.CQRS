//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//
namespace Jeninnet.CQRS.DeferredDelivery;

/// <summary>
/// Shared envelope state for deferred commands. Concrete envelopes close the dispatch over the
/// command type at construction time, so recovery never needs reflection in this assembly.
/// </summary>
/// <typeparam name="TCommand">The command type.</typeparam>
public abstract class DeferredEnvelopeBase<TCommand> : IDeferredEnvelope, ITraceContextCarrier {
    /// <summary>Initializes the envelope.</summary>
    /// <param name="command">The command instance.</param>
    /// <param name="dueUtc">When the command becomes eligible for dispatch.</param>
    /// <param name="expiresAtUtc">When the command expires, or <see langword="null"/>.</param>
    /// <param name="version">The envelope schema version.</param>
    protected DeferredEnvelopeBase(TCommand command, DateTimeOffset dueUtc, DateTimeOffset? expiresAtUtc, int version = 1) {
        Command = command is null ? throw new ArgumentNullException(nameof(command)) : command;
        DueUtc = dueUtc;
        ExpiresAtUtc = expiresAtUtc;
        Version = version < 1 ? 1 : version;
    }

    /// <summary>Gets the command.</summary>
    public TCommand Command { get; }

    /// <inheritdoc />
    public int Version { get; }

    /// <inheritdoc />
    public DateTimeOffset DueUtc { get; }

    /// <inheritdoc />
    public DateTimeOffset? ExpiresAtUtc { get; }

    /// <inheritdoc />
    public string? TenantId { get; init; }

    /// <inheritdoc />
    public string? TraceContext { get; init; }

    /// <inheritdoc />
    object IDeferredEnvelope.Command => Command!;

    /// <inheritdoc />
    public IDeferredEnvelope WithTenant(string? tenantId) =>
        Create(DueUtc, ExpiresAtUtc, Version, tenantId, TraceContext);

    /// <inheritdoc />
    public IDeferredEnvelope WithTraceContext(string? traceContext) =>
        Create(DueUtc, ExpiresAtUtc, Version, TenantId, traceContext);

    /// <inheritdoc />
    public abstract Task DispatchAsync(IServiceProvider services, CancellationToken cancellationToken);

    /// <summary>Creates a copy with the supplied envelope state.</summary>
    /// <param name="dueUtc">When the command becomes eligible for dispatch.</param>
    /// <param name="expiresAtUtc">When the command expires, or <see langword="null"/>.</param>
    /// <param name="version">The envelope schema version.</param>
    /// <param name="tenantId">The tenant, or <see langword="null"/>.</param>
    /// <param name="traceContext">The encoded trace context, or <see langword="null"/>.</param>
    /// <returns>The copied envelope.</returns>
    protected abstract IDeferredEnvelope Create(DateTimeOffset dueUtc, DateTimeOffset? expiresAtUtc, int version, string? tenantId, string? traceContext);
}

/// <summary>
/// A deferred void command. The generic dispatch is closed over the concrete command
/// type at construction time, so recovery can rebuild it without reflection in this
/// assembly (reconstruction lives in the EF Core package).
/// </summary>
/// <typeparam name="TCommand">The command type.</typeparam>
public sealed class DeferredEnvelope<TCommand>(TCommand command, DateTimeOffset dueUtc, DateTimeOffset? expiresAtUtc, int version = 1)
    : DeferredEnvelopeBase<TCommand>(command, dueUtc, expiresAtUtc, version)
    where TCommand : ICommand {
    /// <inheritdoc />
    public override async Task DispatchAsync(IServiceProvider services, CancellationToken cancellationToken) {
        Guard.NotNull(services);

        var tracing = services.GetService<ITransportTracing>();
        using var activity = tracing?.StartConsume(typeof(TCommand).FullName ?? typeof(TCommand).Name, TraceContext);

        await services.GetRequiredService<ICqrsBroker>().DispatchAsync(Command, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    protected override IDeferredEnvelope Create(DateTimeOffset dueUtc, DateTimeOffset? expiresAtUtc, int version, string? tenantId, string? traceContext) =>
        new DeferredEnvelope<TCommand>(Command, dueUtc, expiresAtUtc, version) { TenantId = tenantId, TraceContext = traceContext };
}

/// <summary>
/// A deferred command with a discarded result. Fire-and-forget by contract.
/// </summary>
/// <typeparam name="TCommand">The command type.</typeparam>
/// <typeparam name="TResult">The (discarded) result type.</typeparam>
public sealed class DeferredResultEnvelope<TCommand, TResult>(TCommand command, DateTimeOffset dueUtc, DateTimeOffset? expiresAtUtc, int version = 1)
    : DeferredEnvelopeBase<TCommand>(command, dueUtc, expiresAtUtc, version)
    where TCommand : ICommand<TResult> {
    /// <inheritdoc />
    public override async Task DispatchAsync(IServiceProvider services, CancellationToken cancellationToken) {
        Guard.NotNull(services);

        var tracing = services.GetService<ITransportTracing>();
        using var activity = tracing?.StartConsume(typeof(TCommand).FullName ?? typeof(TCommand).Name, TraceContext);

        await services.GetRequiredService<ICqrsBroker>().DispatchAsync<TCommand, TResult>(Command, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    protected override IDeferredEnvelope Create(DateTimeOffset dueUtc, DateTimeOffset? expiresAtUtc, int version, string? tenantId, string? traceContext) =>
        new DeferredResultEnvelope<TCommand, TResult>(Command, dueUtc, expiresAtUtc, version) { TenantId = tenantId, TraceContext = traceContext };
}
