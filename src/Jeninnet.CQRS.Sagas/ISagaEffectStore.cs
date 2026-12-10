//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//
namespace Jeninnet.CQRS.Sagas;

/// <summary>
/// Atomic saga state + effect persistence plus the lease operations used by
/// <see cref="SagaEffectDispatcher"/>. The in-memory and EF Core stores implement this interface;
/// a custom <see cref="ISagaStore"/> may implement it to opt into durable effects.
/// </summary>
public interface ISagaEffectStore {
    /// <summary>
    /// Saves the saga state and appends the supplied effects in one durable unit. Returns the
    /// effect keys in input order. When <paramref name="effects"/> is empty this is equivalent to
    /// <see cref="ISagaStore.SaveAsync"/>.
    /// </summary>
    /// <param name="sagaId">The correlation id.</param>
    /// <param name="stateType">The concrete state type.</param>
    /// <param name="state">The mutated state.</param>
    /// <param name="expectedVersion">The version read before the transition.</param>
    /// <param name="progress">Compensation progress to persist with the state.</param>
    /// <param name="effects">The outgoing effects to persist atomically.</param>
    /// <param name="cancellationToken">Cancels the write.</param>
    /// <exception cref="SagaConcurrencyException">Another worker wrote the row first.</exception>
    Task<IReadOnlyList<string>> SaveWithEffectsAsync(
        string sagaId,
        Type stateType,
        ISagaState state,
        long expectedVersion,
        SagaProgress progress,
        IReadOnlyList<SagaEffect> effects,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Leases up to <paramref name="batchSize"/> due effects to <paramref name="owner"/>.
    /// Completed, terminally failed, backing-off, and actively leased rows are skipped.
    /// </summary>
    /// <param name="owner">The unique worker owner id.</param>
    /// <param name="batchSize">Maximum rows to claim.</param>
    /// <param name="leaseDuration">How long the claim lasts.</param>
    /// <param name="now">The current UTC time.</param>
    /// <param name="cancellationToken">Cancels the read and claim.</param>
    Task<IReadOnlyList<SagaEffectLease>> LeaseEffectsAsync(
        string owner,
        int batchSize,
        TimeSpan leaseDuration,
        DateTimeOffset now,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Leases one due effect by key, or returns <see langword="null"/> when it is not currently
    /// claimable. Used by the immediate-dispatch path after a successful save.
    /// </summary>
    /// <param name="key">The effect key.</param>
    /// <param name="owner">The unique worker owner id.</param>
    /// <param name="leaseDuration">How long the claim lasts.</param>
    /// <param name="now">The current UTC time.</param>
    /// <param name="cancellationToken">Cancels the read and claim.</param>
    Task<SagaEffectLease?> LeaseEffectAsync(
        string key,
        string owner,
        TimeSpan leaseDuration,
        DateTimeOffset now,
        CancellationToken cancellationToken = default);

    /// <summary>Removes an effect only when <paramref name="owner"/> still holds an unexpired lease.</summary>
    /// <param name="key">The effect key.</param>
    /// <param name="owner">The expected lease owner.</param>
    /// <param name="now">The current UTC time.</param>
    /// <param name="cancellationToken">Cancels the delete.</param>
    Task<bool> CompleteEffectAsync(
        string key,
        string owner,
        DateTimeOffset now,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Records a failed execution, schedules the next attempt, and releases the lease. A terminal
    /// failure keeps the row inspectable with its last error instead of deleting it.
    /// </summary>
    /// <param name="key">The effect key.</param>
    /// <param name="owner">The expected lease owner.</param>
    /// <param name="error">The execution failure.</param>
    /// <param name="attempts">The attempt count after this failure.</param>
    /// <param name="nextAttemptUtc">When the effect becomes eligible again; ignored when terminal.</param>
    /// <param name="now">The current UTC time.</param>
    /// <param name="terminal">Whether the attempt limit was reached.</param>
    /// <param name="cancellationToken">Cancels the update.</param>
    [System.Diagnostics.CodeAnalysis.SuppressMessage(
        "Major Code Smell",
        "S107:Methods should not have too many parameters",
        Justification = "The public lease-failure contract carries the retry state explicitly; grouping it would break the interface contract.")]
    Task<bool> FailEffectAsync(
        string key,
        string owner,
        Exception error,
        int attempts,
        DateTimeOffset nextAttemptUtc,
        DateTimeOffset now,
        bool terminal,
        CancellationToken cancellationToken = default);

    /// <summary>Releases an unprocessed lease so another worker can claim it immediately.</summary>
    /// <param name="key">The effect key.</param>
    /// <param name="owner">The expected lease owner.</param>
    /// <param name="now">The current UTC time.</param>
    /// <param name="cancellationToken">Cancels the update.</param>
    Task<bool> ReleaseEffectAsync(
        string key,
        string owner,
        DateTimeOffset now,
        CancellationToken cancellationToken = default);
}
