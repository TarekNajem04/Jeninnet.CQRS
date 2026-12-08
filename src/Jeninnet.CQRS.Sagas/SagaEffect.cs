//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//
namespace Jeninnet.CQRS.Sagas;

/// <summary>
/// How a durable saga effect is executed after its transition commits.
/// </summary>
public enum SagaEffectKind {
    /// <summary>A void command dispatched through the broker.</summary>
    Command = 0,

    /// <summary>A result-producing command dispatched through the broker; the result is discarded.</summary>
    CommandWithResult = 1,

    /// <summary>A notification published through the broker.</summary>
    Notification = 2,

    /// <summary>A command handed to the deferred scheduler with the effect delay.</summary>
    ScheduledCommand = 3,

    /// <summary>A result-producing command handed to the deferred scheduler with the effect delay.</summary>
    ScheduledCommandWithResult = 4,

    /// <summary>
    /// A saga timeout notification wrapped in <see cref="SagaTimeoutCommand"/> and handed to the
    /// deferred scheduler with the effect delay.
    /// </summary>
    ScheduledTimeout = 5,
}

/// <summary>
/// One outgoing saga effect captured with the state transition. The effect is serialized and
/// stored in the same transaction as the saga row, so a restart can replay it without the
/// original event.
/// </summary>
/// <param name="MessageType">The runtime type of the command or notification.</param>
/// <param name="Message">The message instance produced by the transition.</param>
/// <param name="Kind">The execution shape.</param>
/// <param name="Delay">A non-negative scheduling delay; zero executes immediately.</param>
/// <param name="ResultType">The discarded result type for result-producing command kinds.</param>
public sealed record SagaEffect(
    Type MessageType,
    object Message,
    SagaEffectKind Kind,
    TimeSpan Delay = default,
    Type? ResultType = null) {
    /// <summary>Gets the runtime message type.</summary>
    public Type MessageType { get; } = MessageType ?? throw new ArgumentNullException(nameof(MessageType));

    /// <summary>Gets the message instance.</summary>
    public object Message { get; } = Message ?? throw new ArgumentNullException(nameof(Message));

    /// <summary>Gets the scheduling delay; negative values are clamped to zero.</summary>
    public TimeSpan Delay { get; } = Delay < TimeSpan.Zero ? TimeSpan.Zero : Delay;

    /// <summary>Gets the discarded result type for result-producing command kinds.</summary>
    public Type? ResultType { get; } = ResultType;

    /// <summary>Gets whether the effect must pass through the deferred scheduler.</summary>
    public bool IsScheduled => Kind is SagaEffectKind.ScheduledCommand
        or SagaEffectKind.ScheduledCommandWithResult
        or SagaEffectKind.ScheduledTimeout;

    /// <summary>Gets whether the effect produces a result that is intentionally discarded.</summary>
    public bool HasResult => Kind is SagaEffectKind.CommandWithResult or SagaEffectKind.ScheduledCommandWithResult;
}

/// <summary>
/// A leased saga effect ready to execute. <see cref="Effect"/> is <see langword="null"/> only
/// when <see cref="RebuildError"/> explains why the stored type or payload cannot be read.
/// </summary>
/// <param name="Key">The durable effect key.</param>
/// <param name="TenantId">The tenant that produced the effect; empty without tenancy.</param>
/// <param name="StateTypeName">The assembly-qualified saga state type name.</param>
/// <param name="SagaId">The saga correlation id.</param>
/// <param name="Effect">The rebuilt effect, or <see langword="null"/> for an unreadable row.</param>
/// <param name="Attempts">Failures recorded before this lease.</param>
/// <param name="LeaseExpiresAtUtc">When the current lease expires.</param>
/// <param name="RebuildError">Why the effect could not be rebuilt, when applicable.</param>
public sealed record SagaEffectLease(
    string Key,
    string TenantId,
    string StateTypeName,
    string SagaId,
    SagaEffect? Effect,
    int Attempts,
    DateTimeOffset LeaseExpiresAtUtc,
    string? RebuildError = null) {
    /// <summary>Gets the durable effect key.</summary>
    public string Key { get; } = string.IsNullOrWhiteSpace(Key)
        ? throw new ArgumentException("The effect key is required.", nameof(Key))
        : Key;

    /// <summary>Gets the tenant id; empty without tenancy.</summary>
    public string TenantId { get; } = TenantId ?? string.Empty;

    /// <summary>Gets the assembly-qualified saga state type name.</summary>
    public string StateTypeName { get; } = StateTypeName ?? string.Empty;
}
