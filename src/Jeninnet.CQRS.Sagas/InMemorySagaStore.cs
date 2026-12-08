//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//
namespace Jeninnet.CQRS.Sagas;

/// <summary>
/// In-memory <see cref="ISagaStore"/> and <see cref="ISagaEffectStore"/>: the default for tests and
/// single-process hosts. State and effects are serialized through
/// <see cref="IMessageSerializer"/> on every save and deserialized on every load, so a failed
/// transition never mutates the stored copy and a custom serializer behaves the same as with the
/// EF store.
/// </summary>
/// <param name="serializer">The state serializer. Never <see langword="null"/>.</param>
/// <param name="clock">Stamps the row update time and effect due times; defaults to the system clock.</param>
/// <param name="tenant">The ambient tenant; effects are tenant-scoped.</param>
public sealed class InMemorySagaStore(
    IMessageSerializer serializer,
    TimeProvider? clock = null,
    ITenantContext? tenant = null) : ISagaStore, ISagaEffectStore {
    private readonly IMessageSerializer _serializer = serializer ?? throw new ArgumentNullException(nameof(serializer));
    private readonly TimeProvider _clock = clock ?? TimeProvider.System;
    private readonly ITenantContext? _tenant = tenant;
    private readonly Lock _sync = new();
    private readonly Dictionary<Key, Entry> _entries = [];
    private readonly Dictionary<EffectKey, EffectEntry> _effects = [];

    private string CurrentTenantId => _tenant?.Current ?? string.Empty;

    /// <inheritdoc />
    public Task<SagaRecord?> LoadAsync(string sagaId, Type stateType, CancellationToken cancellationToken = default) {
        ValidateKey(sagaId, stateType);

        Entry? entry;
        lock(_sync) {
            _entries.TryGetValue(new Key(stateType, sagaId), out entry);
        }

        if(entry is null) {
            return Task.FromResult<SagaRecord?>(null);
        }

        var state = _serializer.Deserialize(entry.State, stateType) as ISagaState
            ?? throw new InvalidOperationException($"The stored saga state for '{stateType.FullName}' did not deserialize to {nameof(ISagaState)}.");

        return Task.FromResult<SagaRecord?>(new SagaRecord(sagaId, stateType, state, entry.Version, entry.Progress));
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
    public Task<IReadOnlyList<string>> SaveWithEffectsAsync(
        string sagaId,
        Type stateType,
        ISagaState state,
        long expectedVersion,
        SagaProgress progress,
        IReadOnlyList<SagaEffect> effects,
        CancellationToken cancellationToken = default) {
        ValidateKey(sagaId, stateType);
        Guard.NotNull(state);
        Guard.NotNull(progress);
        Guard.NotNull(effects);

        if(expectedVersion < 0) {
            throw new ArgumentOutOfRangeException(nameof(expectedVersion), expectedVersion, "Expected version must not be negative.");
        }

        var bytes = _serializer.Serialize(state, stateType);
        var storedProgress = Copy(progress);
        var key = new Key(stateType, sagaId);
        var now = _clock.GetUtcNow();
        var tenantId = CurrentTenantId;
        var stateTypeName = TypeName(stateType);
        var prepared = PrepareEffects(effects, tenantId, stateTypeName, sagaId, now);

        lock(_sync) {
            if(expectedVersion is 0) {
                if(_entries.TryGetValue(key, out var existing)) {
                    throw new SagaConcurrencyException(sagaId, stateType, expectedVersion, existing.Version);
                }

                _entries[key] = new Entry(bytes, 1, storedProgress, now);
            } else {
                if(!_entries.TryGetValue(key, out var current)) {
                    throw new SagaConcurrencyException(sagaId, stateType, expectedVersion, -1);
                }

                if(current.Version != expectedVersion) {
                    throw new SagaConcurrencyException(sagaId, stateType, expectedVersion, current.Version);
                }

                _entries[key] = new Entry(bytes, expectedVersion + 1, storedProgress, now);
            }

            foreach(var effect in prepared) {
                _effects[new EffectKey(effect.TenantId, effect.Key)] = effect;
            }
        }

        return Task.FromResult<IReadOnlyList<string>>(prepared.ConvertAll(static effect => effect.Key));
    }

    /// <inheritdoc />
    public Task DeleteAsync(string sagaId, Type stateType, CancellationToken cancellationToken = default) {
        ValidateKey(sagaId, stateType);
        var stateTypeName = TypeName(stateType);

        lock(_sync) {
            _entries.Remove(new Key(stateType, sagaId));

            // A deleted saga must not leave effects that could resurrect a follow-up.
            foreach(var key in _effects
                .Where(pair => string.Equals(pair.Value.SagaId, sagaId, StringComparison.Ordinal) &&
                               string.Equals(pair.Value.StateTypeName, stateTypeName, StringComparison.Ordinal))
                .Select(static pair => pair.Key)
                .ToList()) {
                _effects.Remove(key);
            }
        }

        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public Task<long> CountAsync(Type stateType, CancellationToken cancellationToken = default) {
        Guard.NotNull(stateType);

        lock(_sync) {
            var count = _entries.Keys.LongCount(key => key.StateType == stateType);

            return Task.FromResult(count);
        }
    }

    /// <inheritdoc />
    public Task<IReadOnlyList<SagaSnapshot>> ListAsync(Type stateType, CancellationToken cancellationToken = default) {
        Guard.NotNull(stateType);

        lock(_sync) {
            var entries = _entries
                .Where(pair => pair.Key.StateType == stateType)
                .Select(pair => {
                    var state = _serializer.Deserialize(pair.Value.State, stateType) as ISagaState;

                    return new SagaSnapshot(pair.Key.SagaId, stateType, state?.CurrentState ?? string.Empty, pair.Value.UpdatedAtUtc);
                })
                .ToList();

            return Task.FromResult<IReadOnlyList<SagaSnapshot>>(entries);
        }
    }

    /// <inheritdoc />
    public Task<IReadOnlyList<SagaEffectLease>> LeaseEffectsAsync(
        string owner,
        int batchSize,
        TimeSpan leaseDuration,
        DateTimeOffset now,
        CancellationToken cancellationToken = default) {
        ValidateLease(owner, batchSize, leaseDuration);

        List<EffectEntry> claimed;

        lock(_sync) {
            claimed = _effects.Values
                .Where(effect => IsClaimable(effect, CurrentTenantId, now))
                .OrderBy(static effect => effect.DueUtc)
                .ThenBy(static effect => effect.Key, StringComparer.Ordinal)
                .Take(batchSize)
                .ToList();

            var expiresAtUtc = now + leaseDuration;

            foreach(var effect in claimed) {
                effect.LeaseOwner = owner;
                effect.LeaseExpiresAtUtc = expiresAtUtc;
            }
        }

        return Task.FromResult<IReadOnlyList<SagaEffectLease>>(
            claimed.ConvertAll(effect => Rebuild(effect, now, leaseDuration)));
    }

    /// <inheritdoc />
    public Task<SagaEffectLease?> LeaseEffectAsync(
        string key,
        string owner,
        TimeSpan leaseDuration,
        DateTimeOffset now,
        CancellationToken cancellationToken = default) {
        Guard.NotNullOrWhiteSpace(key);
        ValidateLease(owner, batchSize: 1, leaseDuration);

        EffectEntry? effect;
        var effectKey = new EffectKey(CurrentTenantId, key);

        lock(_sync) {
            if(!_effects.TryGetValue(effectKey, out effect) || !IsClaimable(effect, CurrentTenantId, now)) {
                return Task.FromResult<SagaEffectLease?>(null);
            }

            effect.LeaseOwner = owner;
            effect.LeaseExpiresAtUtc = now + leaseDuration;
        }

        return Task.FromResult<SagaEffectLease?>(Rebuild(effect, now, leaseDuration));
    }

    /// <inheritdoc />
    public Task<bool> CompleteEffectAsync(
        string key,
        string owner,
        DateTimeOffset now,
        CancellationToken cancellationToken = default) {
        Guard.NotNullOrWhiteSpace(key);
        Guard.NotNullOrWhiteSpace(owner);

        lock(_sync) {
            var effectKey = new EffectKey(CurrentTenantId, key);

            if(!_effects.TryGetValue(effectKey, out var effect) || !IsOwnedBy(effect, owner, now)) {
                return Task.FromResult(false);
            }

            _effects.Remove(effectKey);

            return Task.FromResult(true);
        }
    }

    /// <inheritdoc />
    public Task<bool> FailEffectAsync(
        string key,
        string owner,
        Exception error,
        int attempts,
        DateTimeOffset nextAttemptUtc,
        DateTimeOffset now,
        bool terminal,
        CancellationToken cancellationToken = default) {
        Guard.NotNullOrWhiteSpace(key);
        Guard.NotNullOrWhiteSpace(owner);
        Guard.NotNull(error);

        if(attempts < 1) {
            throw new ArgumentOutOfRangeException(nameof(attempts), attempts, "Attempts must be at least 1.");
        }

        lock(_sync) {
            if(!_effects.TryGetValue(new EffectKey(CurrentTenantId, key), out var effect) || !IsOwnedBy(effect, owner, now)) {
                return Task.FromResult(false);
            }

            effect.Attempts = attempts;
            effect.LeaseOwner = null;
            effect.LeaseExpiresAtUtc = null;
            effect.LastErrorType = error.GetType().FullName ?? error.GetType().Name;
            effect.LastErrorMessage = error.Message;
            effect.NextAttemptUtc = terminal ? now : nextAttemptUtc;
            effect.FailedAtUtc = terminal ? now : null;

            return Task.FromResult(true);
        }
    }

    /// <inheritdoc />
    public Task<bool> ReleaseEffectAsync(
        string key,
        string owner,
        DateTimeOffset now,
        CancellationToken cancellationToken = default) {
        Guard.NotNullOrWhiteSpace(key);
        Guard.NotNullOrWhiteSpace(owner);

        lock(_sync) {
            if(!_effects.TryGetValue(new EffectKey(CurrentTenantId, key), out var effect) || !IsOwnedBy(effect, owner, now)) {
                return Task.FromResult(false);
            }

            effect.LeaseOwner = null;
            effect.LeaseExpiresAtUtc = null;

            return Task.FromResult(true);
        }
    }

    private List<EffectEntry> PrepareEffects(IReadOnlyList<SagaEffect> effects, string tenantId, string stateTypeName, string sagaId, DateTimeOffset now) {
        var prepared = new List<EffectEntry>(effects.Count);

        foreach(var effect in effects) {
            var payload = _serializer.Serialize(effect.Message, effect.MessageType);

            prepared.Add(new EffectEntry {
                TenantId = tenantId,
                Key = Guid.NewGuid().ToString("N"),
                SagaId = sagaId,
                StateTypeName = stateTypeName,
                Kind = effect.Kind,
                MessageTypeName = TypeName(effect.MessageType),
                ResultTypeName = effect.ResultType is null ? null : TypeName(effect.ResultType),
                Payload = payload,
                DueUtc = now + effect.Delay,
                NextAttemptUtc = now + effect.Delay,
            });
        }

        return prepared;
    }

    private SagaEffectLease Rebuild(EffectEntry entry, DateTimeOffset now, TimeSpan leaseDuration) {
        var messageType = Type.GetType(entry.MessageTypeName, throwOnError: false);

        if(messageType is null) {
            return new SagaEffectLease(
                entry.Key,
                entry.TenantId,
                entry.StateTypeName,
                entry.SagaId,
                null,
                entry.Attempts,
                entry.LeaseExpiresAtUtc ?? (now + leaseDuration),
                $"The saga effect message type '{entry.MessageTypeName}' could not be resolved.");
        }

        Type? resultType = null;

        if(entry.ResultTypeName is not null) {
            resultType = Type.GetType(entry.ResultTypeName, throwOnError: false);

            if(resultType is null) {
                return new SagaEffectLease(
                    entry.Key,
                    entry.TenantId,
                    entry.StateTypeName,
                    entry.SagaId,
                    null,
                    entry.Attempts,
                    entry.LeaseExpiresAtUtc ?? (now + leaseDuration),
                    $"The saga effect result type '{entry.ResultTypeName}' could not be resolved.");
            }
        }

        object? message;

        try {
            message = _serializer.Deserialize(entry.Payload, messageType);
        }
        catch(Exception exception) {
            return new SagaEffectLease(
                entry.Key,
                entry.TenantId,
                entry.StateTypeName,
                entry.SagaId,
                null,
                entry.Attempts,
                entry.LeaseExpiresAtUtc ?? (now + leaseDuration),
                $"The saga effect payload could not be deserialized: {exception.Message}");
        }

        if(message is null) {
            return new SagaEffectLease(
                entry.Key,
                entry.TenantId,
                entry.StateTypeName,
                entry.SagaId,
                null,
                entry.Attempts,
                entry.LeaseExpiresAtUtc ?? (now + leaseDuration),
                "The saga effect payload deserialized to null.");
        }

        return new SagaEffectLease(
            entry.Key,
            entry.TenantId,
            entry.StateTypeName,
            entry.SagaId,
            new SagaEffect(messageType, message, entry.Kind, TimeSpan.Zero, resultType),
            entry.Attempts,
            entry.LeaseExpiresAtUtc ?? (now + leaseDuration));
    }

    private static bool IsClaimable(EffectEntry effect, string tenantId, DateTimeOffset now) =>
        string.Equals(effect.TenantId, tenantId, StringComparison.Ordinal) &&
        effect.FailedAtUtc is null &&
        effect.NextAttemptUtc <= now &&
        !IsOwnedBy(effect, effect.LeaseOwner, now);

    private static bool IsOwnedBy(EffectEntry effect, string? owner, DateTimeOffset now) =>
        !string.IsNullOrWhiteSpace(owner) &&
        string.Equals(effect.LeaseOwner, owner, StringComparison.Ordinal) &&
        effect.LeaseExpiresAtUtc is { } expiresAtUtc &&
        expiresAtUtc > now;

    private static void ValidateLease(string owner, int batchSize, TimeSpan leaseDuration) {
        Guard.NotNullOrWhiteSpace(owner);

        if(batchSize < 1) {
            throw new ArgumentOutOfRangeException(nameof(batchSize), batchSize, "Batch size must be at least 1.");
        }

        if(leaseDuration <= TimeSpan.Zero) {
            throw new ArgumentOutOfRangeException(nameof(leaseDuration), leaseDuration, "Lease duration must be greater than zero.");
        }
    }

    private static string TypeName(Type type) =>
        type.AssemblyQualifiedName ?? type.FullName ?? type.Name;

    private static SagaProgress Copy(SagaProgress progress) =>
        new(
            [.. progress.CompletedSteps],
            new HashSet<string>(progress.CompensatedSteps, StringComparer.Ordinal),
            new HashSet<string>(progress.Actions, StringComparer.Ordinal));

    private static void ValidateKey(string sagaId, Type stateType) {
        Guard.NotNullOrWhiteSpace(sagaId);
        Guard.NotNull(stateType);
    }

    private readonly record struct Key(Type StateType, string SagaId);

    private readonly record struct EffectKey(string TenantId, string Key);

    private sealed record Entry(byte[] State, long Version, SagaProgress Progress, DateTimeOffset UpdatedAtUtc);

    private sealed class EffectEntry {
        internal string TenantId { get; init; } = string.Empty;
        internal string Key { get; init; } = string.Empty;
        internal string SagaId { get; init; } = string.Empty;
        internal string StateTypeName { get; init; } = string.Empty;
        internal SagaEffectKind Kind { get; init; }
        internal string MessageTypeName { get; init; } = string.Empty;
        internal string? ResultTypeName { get; init; }
        internal byte[] Payload { get; init; } = [];
        internal DateTimeOffset DueUtc { get; init; }
        internal DateTimeOffset NextAttemptUtc { get; set; }
        internal int Attempts { get; set; }
        internal string? LeaseOwner { get; set; }
        internal DateTimeOffset? LeaseExpiresAtUtc { get; set; }
        internal DateTimeOffset? FailedAtUtc { get; set; }
        internal string? LastErrorType { get; set; }
        internal string? LastErrorMessage { get; set; }
    }
}
