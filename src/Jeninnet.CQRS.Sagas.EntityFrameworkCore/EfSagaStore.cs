//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//
namespace Jeninnet.CQRS.Sagas.EntityFrameworkCore;

/// <summary>
/// Durable <see cref="ISagaStore"/> and <see cref="ISagaEffectStore"/> on Entity Framework Core.
/// Every operation opens a short-lived context; the state and its outgoing effects are written by
/// one <c>SaveChanges</c> call, so a crash cannot persist one without the other. The version token
/// remains the concurrency guard for the saga row, and the effect version guards lease updates.
/// </summary>
/// <param name="factory">Creates contexts. Never <see langword="null"/>.</param>
/// <param name="serializer">Serializes the state and effect payloads. Never <see langword="null"/>.</param>
/// <param name="clock">Stamps creation/update times; defaults to the system clock.</param>
/// <param name="tenant">The ambient tenant; effects are tenant-scoped.</param>
public sealed class EfSagaStore(
    IDbContextFactory<SagaDbContext> factory,
    IMessageSerializer serializer,
    TimeProvider? clock = null,
    ITenantContext? tenant = null) : ISagaStore, ISagaEffectStore {
    private const int ErrorTypeLength = 1024;
    private const int ErrorMessageLength = 2048;

    private readonly IDbContextFactory<SagaDbContext> _factory = factory ?? throw new ArgumentNullException(nameof(factory));
    private readonly IMessageSerializer _serializer = serializer ?? throw new ArgumentNullException(nameof(serializer));
    private readonly TimeProvider _clock = clock ?? TimeProvider.System;
    private readonly ITenantContext? _tenant = tenant;

    private string CurrentTenantId => _tenant?.Current ?? string.Empty;

    /// <inheritdoc />
    public async Task<SagaRecord?> LoadAsync(string sagaId, Type stateType, CancellationToken cancellationToken = default) {
        ValidateKey(sagaId, stateType);

        var stateTypeName = TypeName(stateType);
        await using var db = await _factory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        var entity = await db.Sagas
            .AsNoTracking()
            .FirstOrDefaultAsync(record => record.SagaId == sagaId && record.StateType == stateTypeName, cancellationToken)
            .ConfigureAwait(false);

        if(entity is null) {
            return null;
        }

        var state = _serializer.Deserialize(entity.State, stateType) as ISagaState
            ?? throw new InvalidOperationException($"The stored saga state for '{stateType.FullName}' did not deserialize to {nameof(ISagaState)}.");

        return new SagaRecord(sagaId, stateType, state, entity.Version, ReadProgress(entity.Progress));
    }

    /// <inheritdoc />
    public Task SaveAsync(
        string sagaId,
        Type stateType,
        ISagaState state,
        long expectedVersion,
        SagaProgress progress,
        CancellationToken cancellationToken = default) =>
        SaveWithEffectsAsync(sagaId, stateType, state, expectedVersion, progress, [], cancellationToken);

    /// <inheritdoc />
    public async Task<IReadOnlyList<string>> SaveWithEffectsAsync(
        string sagaId,
        Type stateType,
        ISagaState state,
        long expectedVersion,
        SagaProgress progress,
        IReadOnlyList<SagaEffect> effects,
        CancellationToken cancellationToken = default) {
        ValidateKey(sagaId, stateType);
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(progress);
        ArgumentNullException.ThrowIfNull(effects);

        if(expectedVersion < 0) {
            throw new ArgumentOutOfRangeException(nameof(expectedVersion), expectedVersion, "Expected version must not be negative.");
        }

        var stateTypeName = TypeName(stateType);
        var payload = _serializer.Serialize(state, stateType);
        var progressJson = WriteProgress(progress);
        var now = _clock.GetUtcNow();
        var prepared = PrepareEffects(effects, sagaId, stateTypeName, now);

        await using var db = await _factory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);

        if(expectedVersion is 0) {
            db.Sagas.Add(new SagaRecordEntity {
                SagaId = sagaId,
                StateType = stateTypeName,
                State = payload,
                CurrentState = state.CurrentState,
                Progress = progressJson,
                Version = 1,
                CreatedAtUtc = now,
                UpdatedAtUtc = now,
            });
        } else {
            var existing = await db.Sagas
                .FirstOrDefaultAsync(record => record.SagaId == sagaId && record.StateType == stateTypeName, cancellationToken)
                .ConfigureAwait(false);

            if(existing is null) {
                throw new SagaConcurrencyException(sagaId, stateType, expectedVersion, -1);
            }

            if(existing.Version != expectedVersion) {
                throw new SagaConcurrencyException(sagaId, stateType, expectedVersion, existing.Version);
            }

            existing.State = payload;
            existing.CurrentState = state.CurrentState;
            existing.Progress = progressJson;
            existing.Version = expectedVersion + 1;
            existing.UpdatedAtUtc = now;
        }

        db.SagaEffects.AddRange(prepared);

        try {
            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }
        catch(DbUpdateException exception) {
            // The state insert/update and the effect inserts share this transaction. A PK or
            // version conflict means another writer won; the caller reloads and retries.
            throw new SagaConcurrencyException(sagaId, stateType, expectedVersion, -1, exception);
        }

        return prepared.ConvertAll(static effect => effect.Key);
    }

    /// <inheritdoc />
    public async Task DeleteAsync(string sagaId, Type stateType, CancellationToken cancellationToken = default) {
        ValidateKey(sagaId, stateType);

        var stateTypeName = TypeName(stateType);
        await using var db = await _factory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);

        await db.SagaEffects
            .Where(record => record.SagaId == sagaId && record.StateType == stateTypeName)
            .ExecuteDeleteAsync(cancellationToken)
            .ConfigureAwait(false);
        await db.Sagas
            .Where(record => record.SagaId == sagaId && record.StateType == stateTypeName)
            .ExecuteDeleteAsync(cancellationToken)
            .ConfigureAwait(false);

        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task<long> CountAsync(Type stateType, CancellationToken cancellationToken = default) {
        ArgumentNullException.ThrowIfNull(stateType);

        var stateTypeName = TypeName(stateType);
        await using var db = await _factory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);

        return await db.Sagas
            .AsNoTracking()
            .LongCountAsync(record => record.StateType == stateTypeName, cancellationToken)
            .ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<SagaSnapshot>> ListAsync(Type stateType, CancellationToken cancellationToken = default) {
        ArgumentNullException.ThrowIfNull(stateType);

        var stateTypeName = TypeName(stateType);
        await using var db = await _factory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        var rows = await db.Sagas
            .AsNoTracking()
            .Where(record => record.StateType == stateTypeName)
            .Select(static record => new { record.SagaId, record.CurrentState, record.UpdatedAtUtc })
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        return rows
            .ConvertAll(row => new SagaSnapshot(row.SagaId, stateType, row.CurrentState, row.UpdatedAtUtc));
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<SagaEffectLease>> LeaseEffectsAsync(
        string owner,
        int batchSize,
        TimeSpan leaseDuration,
        DateTimeOffset now,
        CancellationToken cancellationToken = default) {
        ValidateLease(owner, batchSize, leaseDuration);

        await using var db = await _factory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        var tenantId = CurrentTenantId;
        var nowUtc = now.UtcDateTime;
        var candidates = await db.SagaEffects
            .AsNoTracking()
            .Where(record => record.TenantId == tenantId &&
                             record.FailedAtUtc == null &&
                             record.NextAttemptUtc <= nowUtc &&
                             (record.LeaseOwner == null ||
                              record.LeaseExpiresAtUtc == null ||
                              record.LeaseExpiresAtUtc <= nowUtc))
            .OrderBy(static record => record.DueUtc)
            .ThenBy(static record => record.Key)
            .Take(batchSize)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        if(candidates.Count is 0) {
            return [];
        }

        var claimed = new List<string>(candidates.Count);
        var leaseExpiresAtUtc = (now + leaseDuration).UtcDateTime;

        foreach(var candidate in candidates) {
            var version = candidate.Version;
            var updated = await db.SagaEffects
                .Where(record => record.TenantId == candidate.TenantId && record.Key == candidate.Key && record.Version == version)
                .ExecuteUpdateAsync(
                    setters => setters
                        .SetProperty(static record => record.LeaseOwner, owner)
                        .SetProperty(static record => record.LeaseExpiresAtUtc, leaseExpiresAtUtc)
                        .SetProperty(static record => record.Version, version + 1),
                    cancellationToken).ConfigureAwait(false);

            if(updated is not 1) {
                break;
            }

            claimed.Add(candidate.Key);
        }

        if(claimed.Count is 0) {
            return [];
        }

        var records = await db.SagaEffects
            .AsNoTracking()
            .Where(record => record.TenantId == tenantId && claimed.Contains(record.Key) && record.LeaseOwner == owner)
            .OrderBy(static record => record.DueUtc)
            .ThenBy(static record => record.Key)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        return records.ConvertAll(record => Rebuild(record, now, leaseDuration));
    }

    /// <inheritdoc />
    public async Task<SagaEffectLease?> LeaseEffectAsync(
        string key,
        string owner,
        TimeSpan leaseDuration,
        DateTimeOffset now,
        CancellationToken cancellationToken = default) {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        ValidateLease(owner, batchSize: 1, leaseDuration);

        await using var db = await _factory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        var tenantId = CurrentTenantId;
        var nowUtc = now.UtcDateTime;
        var candidate = await db.SagaEffects
            .AsNoTracking()
            .FirstOrDefaultAsync(record => record.TenantId == tenantId &&
                                           record.Key == key &&
                                           record.FailedAtUtc == null &&
                                           record.NextAttemptUtc <= nowUtc &&
                                           (record.LeaseOwner == null ||
                                            record.LeaseExpiresAtUtc == null ||
                                            record.LeaseExpiresAtUtc <= nowUtc),
                cancellationToken)
            .ConfigureAwait(false);

        if(candidate is null) {
            return null;
        }

        var version = candidate.Version;
        var leaseExpiresAtUtc = (now + leaseDuration).UtcDateTime;
        var updated = await db.SagaEffects
            .Where(record => record.TenantId == candidate.TenantId && record.Key == candidate.Key && record.Version == version)
            .ExecuteUpdateAsync(
                setters => setters
                    .SetProperty(static record => record.LeaseOwner, owner)
                    .SetProperty(static record => record.LeaseExpiresAtUtc, leaseExpiresAtUtc)
                    .SetProperty(static record => record.Version, version + 1),
                cancellationToken).ConfigureAwait(false);

        if(updated is not 1) {
            return null;
        }

        var claimed = await db.SagaEffects
            .AsNoTracking()
            .FirstAsync(record => record.TenantId == tenantId && record.Key == key && record.LeaseOwner == owner, cancellationToken)
            .ConfigureAwait(false);

        return Rebuild(claimed, now, leaseDuration);
    }

    /// <inheritdoc />
    public async Task<bool> CompleteEffectAsync(
        string key,
        string owner,
        DateTimeOffset now,
        CancellationToken cancellationToken = default) {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        ArgumentException.ThrowIfNullOrWhiteSpace(owner);

        await using var db = await _factory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        var nowUtc = now.UtcDateTime;
        var deleted = await db.SagaEffects
            .Where(record => record.TenantId == CurrentTenantId &&
                             record.Key == key &&
                             record.LeaseOwner == owner &&
                             record.LeaseExpiresAtUtc != null &&
                             record.LeaseExpiresAtUtc > nowUtc)
            .ExecuteDeleteAsync(cancellationToken)
            .ConfigureAwait(false);

        return deleted is 1;
    }

    /// <inheritdoc />
    public async Task<bool> FailEffectAsync(
        string key,
        string owner,
        Exception error,
        int attempts,
        DateTimeOffset nextAttemptUtc,
        DateTimeOffset now,
        bool terminal,
        CancellationToken cancellationToken = default) {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        ArgumentException.ThrowIfNullOrWhiteSpace(owner);
        ArgumentNullException.ThrowIfNull(error);

        if(attempts < 1) {
            throw new ArgumentOutOfRangeException(nameof(attempts), attempts, "Attempts must be at least 1.");
        }

        var errorType = Truncate(error.GetType().FullName ?? error.GetType().Name, ErrorTypeLength);
        var errorMessage = Truncate(error.Message, ErrorMessageLength);
        var nowUtc = now.UtcDateTime;
        var nextUtc = nextAttemptUtc.UtcDateTime;

        await using var db = await _factory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        var updated = await db.SagaEffects
            .Where(record => record.TenantId == CurrentTenantId &&
                             record.Key == key &&
                             record.LeaseOwner == owner &&
                             record.LeaseExpiresAtUtc != null &&
                             record.LeaseExpiresAtUtc > nowUtc)
            .ExecuteUpdateAsync(
                setters => setters
                    .SetProperty(static record => record.Attempts, attempts)
                    .SetProperty(static record => record.NextAttemptUtc, terminal ? nowUtc : nextUtc)
                    .SetProperty(static record => record.FailedAtUtc, terminal ? nowUtc : (DateTime?)null)
                    .SetProperty(static record => record.LastErrorType, errorType)
                    .SetProperty(static record => record.LastErrorMessage, errorMessage)
                    .SetProperty(static record => record.LeaseOwner, (string?)null)
                    .SetProperty(static record => record.LeaseExpiresAtUtc, (DateTime?)null)
                    .SetProperty(static record => record.Version, record => record.Version + 1),
                cancellationToken).ConfigureAwait(false);

        return updated > 0;
    }

    /// <inheritdoc />
    public async Task<bool> ReleaseEffectAsync(
        string key,
        string owner,
        DateTimeOffset now,
        CancellationToken cancellationToken = default) {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        ArgumentException.ThrowIfNullOrWhiteSpace(owner);

        await using var db = await _factory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        var nowUtc = now.UtcDateTime;
        var updated = await db.SagaEffects
            .Where(record => record.TenantId == CurrentTenantId &&
                             record.Key == key &&
                             record.LeaseOwner == owner &&
                             record.LeaseExpiresAtUtc != null &&
                             record.LeaseExpiresAtUtc > nowUtc)
            .ExecuteUpdateAsync(
                setters => setters
                    .SetProperty(static record => record.LeaseOwner, (string?)null)
                    .SetProperty(static record => record.LeaseExpiresAtUtc, (DateTime?)null)
                    .SetProperty(static record => record.Version, record => record.Version + 1),
                cancellationToken).ConfigureAwait(false);

        return updated > 0;
    }

    private List<SagaEffectRecord> PrepareEffects(IReadOnlyList<SagaEffect> effects, string sagaId, string stateTypeName, DateTimeOffset now) {
        var prepared = new List<SagaEffectRecord>(effects.Count);

        foreach(var effect in effects) {
            var dueUtc = (now + effect.Delay).UtcDateTime;

            prepared.Add(new SagaEffectRecord {
                TenantId = CurrentTenantId,
                Key = Guid.NewGuid().ToString("N"),
                SagaId = sagaId,
                StateType = stateTypeName,
                Kind = (int)effect.Kind,
                MessageType = TypeName(effect.MessageType),
                ResultType = effect.ResultType is null ? null : TypeName(effect.ResultType),
                Payload = _serializer.Serialize(effect.Message, effect.MessageType),
                DueUtc = dueUtc,
                NextAttemptUtc = dueUtc,
                CreatedAtUtc = now.UtcDateTime,
                Version = 0,
            });
        }

        return prepared;
    }

    private SagaEffectLease Rebuild(SagaEffectRecord record, DateTimeOffset now, TimeSpan leaseDuration) {
        var leaseExpiresAtUtc = record.LeaseExpiresAtUtc is { } leaseExpiry
            ? new DateTimeOffset(DateTime.SpecifyKind(leaseExpiry, DateTimeKind.Utc))
            : now + leaseDuration;
        var messageType = Type.GetType(record.MessageType, throwOnError: false);

        if(messageType is null) {
            return RebuildFailure(record, leaseExpiresAtUtc, $"The saga effect message type '{record.MessageType}' could not be resolved.");
        }

        Type? resultType = null;

        if(record.ResultType is not null) {
            resultType = Type.GetType(record.ResultType, throwOnError: false);

            if(resultType is null) {
                return RebuildFailure(record, leaseExpiresAtUtc, $"The saga effect result type '{record.ResultType}' could not be resolved.");
            }
        }

        object? message;

        try {
            message = _serializer.Deserialize(record.Payload, messageType);
        }
        catch(Exception exception) {
            return RebuildFailure(record, leaseExpiresAtUtc, $"The saga effect payload could not be deserialized: {exception.Message}");
        }

        if(message is null) {
            return RebuildFailure(record, leaseExpiresAtUtc, "The saga effect payload deserialized to null.");
        }

        try {
            var effect = new SagaEffect(messageType, message, (SagaEffectKind)record.Kind, TimeSpan.Zero, resultType);

            return new SagaEffectLease(record.Key, record.TenantId, record.StateType, record.SagaId, effect, record.Attempts, leaseExpiresAtUtc);
        }
        catch(Exception exception) {
            return RebuildFailure(record, leaseExpiresAtUtc, $"The saga effect metadata is invalid: {exception.Message}");
        }
    }

    private static SagaEffectLease RebuildFailure(SagaEffectRecord record, DateTimeOffset leaseExpiresAtUtc, string error) =>
        new(record.Key, record.TenantId, record.StateType, record.SagaId, null, record.Attempts, leaseExpiresAtUtc, error);

    private static string? Truncate(string? value, int maxLength) =>
        value is null || value.Length <= maxLength ? value : value[..maxLength];

    private static string TypeName(Type type) =>
        type.AssemblyQualifiedName ?? type.FullName ?? type.Name;

    private static SagaProgress ReadProgress(string? json) {
        if(string.IsNullOrWhiteSpace(json)) {
            return SagaProgress.Empty;
        }

        var dto = JsonSerializer.Deserialize<ProgressDto>(json)
            ?? throw new InvalidOperationException("The stored saga progress is empty or corrupt.");

        return new SagaProgress(
            dto.CompletedSteps ?? [],
            new HashSet<string>(dto.CompensatedSteps ?? [], StringComparer.Ordinal),
            new HashSet<string>(dto.ExecutedActions ?? [], StringComparer.Ordinal));
    }

    private static string WriteProgress(SagaProgress progress) =>
        JsonSerializer.Serialize(new ProgressDto(
            [.. progress.CompletedSteps],
            [.. progress.CompensatedSteps.Order(StringComparer.Ordinal)],
            [.. progress.Actions.Order(StringComparer.Ordinal)]));

    private sealed record ProgressDto(string[]? CompletedSteps, string[]? CompensatedSteps, string[]? ExecutedActions = null);

    private static void ValidateKey(string sagaId, Type stateType) {
        ArgumentException.ThrowIfNullOrWhiteSpace(sagaId);
        ArgumentNullException.ThrowIfNull(stateType);
    }

    private static void ValidateLease(string owner, int batchSize, TimeSpan leaseDuration) {
        ArgumentException.ThrowIfNullOrWhiteSpace(owner);

        if(batchSize < 1) {
            throw new ArgumentOutOfRangeException(nameof(batchSize), batchSize, "Batch size must be at least 1.");
        }

        if(leaseDuration <= TimeSpan.Zero) {
            throw new ArgumentOutOfRangeException(nameof(leaseDuration), leaseDuration, "Lease duration must be greater than zero.");
        }
    }
}
