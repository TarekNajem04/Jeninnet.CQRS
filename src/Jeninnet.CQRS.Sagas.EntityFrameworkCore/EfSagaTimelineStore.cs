//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//
namespace Jeninnet.CQRS.Sagas.EntityFrameworkCore;

/// <summary>
/// Durable <see cref="ISagaTimelineStore"/> over <see cref="SagaDbContext"/>. Entries survive a
/// restart; the store trims rows beyond <see cref="SagaTimelineOptions.MaxEntriesPerSaga"/> after
/// each append so a hot saga cannot grow without bound.
/// </summary>
public sealed class EfSagaTimelineStore : ISagaTimelineStore {
    private readonly IDbContextFactory<SagaDbContext> _contextFactory;
    private readonly int _maxEntries;
    private readonly ITenantContext? _tenant;

    /// <summary>Initializes the store.</summary>
    /// <param name="contextFactory">The saga context factory. Never <see langword="null"/>.</param>
    /// <param name="options">Retention bounds. Never <see langword="null"/>.</param>
    /// <param name="tenant">The ambient tenant; timeline rows are tenant-scoped.</param>
    public EfSagaTimelineStore(
        IDbContextFactory<SagaDbContext> contextFactory,
        IOptions<SagaTimelineOptions> options,
        ITenantContext? tenant = null) {
        ArgumentNullException.ThrowIfNull(contextFactory);
        ArgumentNullException.ThrowIfNull(options);

        _contextFactory = contextFactory;
        _tenant = tenant;
        _maxEntries = options.Value.MaxEntriesPerSaga;
        if(_maxEntries < 1) {
            throw new ArgumentOutOfRangeException(
                nameof(options),
                _maxEntries,
                "SagaTimelineOptions.MaxEntriesPerSaga must be at least 1.");
        }
    }

    private string CurrentTenantId => _tenant?.Current ?? string.Empty;

    /// <inheritdoc />
    public async Task AppendAsync(SagaTimelineEntry entry, CancellationToken cancellationToken = default) {
        ArgumentNullException.ThrowIfNull(entry);

        await using var db = await _contextFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        var tenantId = CurrentTenantId;
        db.SagaTimeline.Add(new SagaTimelineRecordEntity {
            TenantId = tenantId,
            StateType = entry.StateType,
            SagaId = entry.SagaId,
            TimestampUtc = entry.TimestampUtc,
            Kind = entry.Kind,
            FromState = entry.FromState,
            ToState = entry.ToState,
            MessageType = entry.MessageType,
            Status = entry.Status,
            Version = entry.Version,
            IsTimeout = entry.IsTimeout,
            StepId = entry.StepId,
            ErrorType = entry.ErrorType,
            ErrorMessage = entry.ErrorMessage,
        });

        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        await TrimAsync(db, tenantId, entry.StateType, entry.SagaId, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<SagaTimelineEntry>> ListAsync(
        string stateType,
        string sagaId,
        int limit = 200,
        CancellationToken cancellationToken = default) {
        ArgumentNullException.ThrowIfNull(stateType);
        ArgumentNullException.ThrowIfNull(sagaId);

        var take = limit < 1 ? 1 : limit > 1000 ? 1000 : limit;
        var tenantId = CurrentTenantId;
        await using var db = await _contextFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        var rows = await db.SagaTimeline
            .AsNoTracking()
            .Where(row => row.TenantId == tenantId && row.StateType == stateType && row.SagaId == sagaId)
            .OrderByDescending(row => row.Id)
            .Take(take)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        rows.Reverse();

        return rows.ConvertAll(static row => new SagaTimelineEntry(
            row.SagaId,
            row.StateType,
            row.TimestampUtc,
            row.Kind,
            row.FromState,
            row.ToState,
            row.MessageType,
            row.Status,
            row.Version,
            row.IsTimeout,
            row.StepId,
            row.ErrorType,
            row.ErrorMessage));
    }

    private async Task TrimAsync(SagaDbContext db, string tenantId, string stateType, string sagaId, CancellationToken cancellationToken) {
        var count = await db.SagaTimeline
            .CountAsync(row => row.TenantId == tenantId && row.StateType == stateType && row.SagaId == sagaId, cancellationToken)
            .ConfigureAwait(false);

        if(count <= _maxEntries) {
            return;
        }

        var removeCount = count - _maxEntries;
        var ids = await db.SagaTimeline
            .Where(row => row.TenantId == tenantId && row.StateType == stateType && row.SagaId == sagaId)
            .OrderBy(row => row.Id)
            .Select(row => row.Id)
            .Take(removeCount)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        if(ids.Count == 0) {
            return;
        }

        await db.SagaTimeline
            .Where(row => ids.Contains(row.Id))
            .ExecuteDeleteAsync(cancellationToken)
            .ConfigureAwait(false);
    }
}
