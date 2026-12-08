//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//

namespace Jeninnet.CQRS.Sagas;

/// <summary>
/// Bounded in-memory <see cref="ISagaTimelineStore"/>. Entries are kept per saga in append order;
/// the oldest entries are trimmed when <see cref="SagaTimelineOptions.MaxEntriesPerSaga"/> is
/// exceeded. Use the EF Core package when the timeline must survive a restart.
/// </summary>
public sealed class InMemorySagaTimelineStore : ISagaTimelineStore {
    private readonly Lock _sync = new();
    private readonly Dictionary<Key, List<SagaTimelineEntry>> _entries = [];
    private readonly int _maxEntries;
    private readonly ITenantContext? _tenant;

    /// <summary>Initializes the store.</summary>
    /// <param name="options">Retention bounds. Never <see langword="null"/>.</param>
    /// <param name="tenant">The ambient tenant; timeline rows are tenant-scoped.</param>
    public InMemorySagaTimelineStore(IOptions<SagaTimelineOptions> options, ITenantContext? tenant = null) {
        Guard.NotNull(options);

        _tenant = tenant;
        _maxEntries = options.Value.MaxEntriesPerSaga;
        if(_maxEntries < 1) {
            throw new ArgumentOutOfRangeException(
                nameof(options),
                _maxEntries,
                "SagaTimelineOptions.MaxEntriesPerSaga must be at least 1.");
        }
    }

    /// <inheritdoc />
    public Task AppendAsync(SagaTimelineEntry entry, CancellationToken cancellationToken = default) {
        Guard.NotNull(entry);
        cancellationToken.ThrowIfCancellationRequested();

        var key = new Key(CurrentTenantId, entry.StateType, entry.SagaId);
        lock(_sync) {
            if(!_entries.TryGetValue(key, out var rows)) {
                rows = [];
                _entries.Add(key, rows);
            }

            rows.Add(entry);
            if(rows.Count > _maxEntries) {
                rows.RemoveRange(0, rows.Count - _maxEntries);
            }
        }

        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public Task<IReadOnlyList<SagaTimelineEntry>> ListAsync(
        string stateType,
        string sagaId,
        int limit = 200,
        CancellationToken cancellationToken = default) {
        Guard.NotNull(stateType);
        Guard.NotNull(sagaId);
        cancellationToken.ThrowIfCancellationRequested();

        var take = limit < 1 ? 1 : limit > 1000 ? 1000 : limit;
        lock(_sync) {
            if(!_entries.TryGetValue(new Key(CurrentTenantId, stateType, sagaId), out var rows) || rows.Count == 0) {
                return Task.FromResult<IReadOnlyList<SagaTimelineEntry>>([]);
            }

            var skip = Math.Max(0, rows.Count - take);

            return Task.FromResult<IReadOnlyList<SagaTimelineEntry>>(rows.Skip(skip).ToArray());
        }
    }

    private string CurrentTenantId => _tenant?.Current ?? string.Empty;

    private readonly record struct Key(string TenantId, string StateType, string SagaId);
}
