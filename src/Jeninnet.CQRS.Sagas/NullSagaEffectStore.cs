//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//
namespace Jeninnet.CQRS.Sagas;

/// <summary>
/// Effect-store placeholder used when the configured <see cref="ISagaStore"/> does not implement
/// <see cref="ISagaEffectStore"/>. The dispatcher falls back to the historical immediate-dispatch
/// path and the hosted effect pump idles.
/// </summary>
internal sealed class NullSagaEffectStore : ISagaEffectStore {
    /// <summary>Gets the shared placeholder.</summary>
    internal static NullSagaEffectStore Instance { get; } = new();

    private NullSagaEffectStore() { }

    /// <inheritdoc />
    public Task<IReadOnlyList<string>> SaveWithEffectsAsync(
        string sagaId,
        Type stateType,
        ISagaState state,
        long expectedVersion,
        SagaProgress progress,
        IReadOnlyList<SagaEffect> effects,
        CancellationToken cancellationToken = default) =>
        throw new NotSupportedException("The configured saga store does not persist durable effects.");

    /// <inheritdoc />
    public Task<IReadOnlyList<SagaEffectLease>> LeaseEffectsAsync(
        string owner,
        int batchSize,
        TimeSpan leaseDuration,
        DateTimeOffset now,
        CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<SagaEffectLease>>([]);

    /// <inheritdoc />
    public Task<SagaEffectLease?> LeaseEffectAsync(
        string key,
        string owner,
        TimeSpan leaseDuration,
        DateTimeOffset now,
        CancellationToken cancellationToken = default) =>
        Task.FromResult<SagaEffectLease?>(null);

    /// <inheritdoc />
    public Task<bool> CompleteEffectAsync(
        string key,
        string owner,
        DateTimeOffset now,
        CancellationToken cancellationToken = default) =>
        Task.FromResult(false);

    /// <inheritdoc />
    public Task<bool> FailEffectAsync(
        string key,
        string owner,
        Exception error,
        int attempts,
        DateTimeOffset nextAttemptUtc,
        DateTimeOffset now,
        bool terminal,
        CancellationToken cancellationToken = default) =>
        Task.FromResult(false);

    /// <inheritdoc />
    public Task<bool> ReleaseEffectAsync(
        string key,
        string owner,
        DateTimeOffset now,
        CancellationToken cancellationToken = default) =>
        Task.FromResult(false);
}
