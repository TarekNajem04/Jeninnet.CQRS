//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//

using System.Text;
using Jeninnet.CQRS.Administration;
using Microsoft.EntityFrameworkCore;

namespace Jeninnet.CQRS.Sagas.EntityFrameworkCore.Administration;

/// <summary>EF Core admin operations for saga rows.</summary>
public sealed class EfSagaAdminStore(
    IDbContextFactory<SagaDbContext> contextFactory,
    TimeProvider clock,
    IServiceProvider services) : ISagaAdminStore {
    private readonly IDbContextFactory<SagaDbContext> _contextFactory = contextFactory ?? throw new ArgumentNullException(nameof(contextFactory));
    private readonly TimeProvider _clock = clock ?? throw new ArgumentNullException(nameof(clock));
    private readonly IServiceProvider _services = services ?? throw new ArgumentNullException(nameof(services));

    /// <inheritdoc />
    public async Task<IReadOnlyList<AdminMessageSummary>> ListAsync(AdminMessageFilter filter, CancellationToken cancellationToken = default) {
        ArgumentNullException.ThrowIfNull(filter);

        await using var db = await _contextFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        var query = BuildQuery(db, filter);
        var candidates = await query
            .AsNoTracking()
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        var rows = candidates
            .Where(row => Matches(row, filter))
            .OrderByDescending(static row => row.UpdatedAtUtc)
            .Skip(Math.Max(filter.Offset, 0))
            .Take(Math.Clamp(filter.Limit, 1, 1000))
            .Select(ToSummary)
            .ToList();

        return rows;
    }

    /// <inheritdoc />
    public async Task<AdminMessageDetails?> GetAsync(string stateType, string sagaId, CancellationToken cancellationToken = default) {
        ArgumentNullException.ThrowIfNull(stateType);
        ArgumentNullException.ThrowIfNull(sagaId);

        await using var db = await _contextFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        var row = await db.Sagas
            .AsNoTracking()
            .FirstOrDefaultAsync(row => row.StateType == stateType && row.SagaId == sagaId, cancellationToken)
            .ConfigureAwait(false);

        return row is null
            ? null
            : new AdminMessageDetails(ToSummary(row), Encoding.UTF8.GetString(row.State));
    }

    /// <inheritdoc />
    public async Task<AdminOperationResult> MarkTerminalAsync(string actor, string stateType, string sagaId, CancellationToken cancellationToken = default) {
        ArgumentNullException.ThrowIfNull(actor);
        ArgumentNullException.ThrowIfNull(stateType);
        ArgumentNullException.ThrowIfNull(sagaId);

        var success = false;
        var matched = 0;
        var affected = 0;
        string? error = null;
        try {
            await using var db = await _contextFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
            var row = await db.Sagas
                .FirstOrDefaultAsync(row => row.StateType == stateType && row.SagaId == sagaId, cancellationToken)
                .ConfigureAwait(false);

            if(row is null) {
                error = "not found";

                return new AdminOperationResult(sagaId, false, error);
            }

            matched = 1;
            row.CurrentState = "Terminal";
            row.UpdatedAtUtc = _clock.GetUtcNow();
            row.Version++;
            affected = await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            success = true;

            return new AdminOperationResult(sagaId, true);
        }
        catch(Exception exception) {
            error = exception.Message;
            throw;
        }
        finally {
            await WriteAuditAsync(
                new AdminAuditRecord(DateTimeOffset.UtcNow, actor, "saga", "mark-terminal", new AdminMessageFilter { Limit = 1 }, matched, affected, false, success, error),
                cancellationToken).ConfigureAwait(false);
        }
    }

    private static IQueryable<SagaRecordEntity> BuildQuery(SagaDbContext db, AdminMessageFilter filter) {
        IQueryable<SagaRecordEntity> query = db.Sagas;

        if(!string.IsNullOrWhiteSpace(filter.MessageType)) {
            query = query.Where(row => row.StateType.Contains(filter.MessageType));
        }

        if(!string.IsNullOrWhiteSpace(filter.CorrelationId)) {
            query = query.Where(row => row.SagaId.Contains(filter.CorrelationId));
        }

        if(!string.IsNullOrWhiteSpace(filter.Status)) {
            query = query.Where(row => row.CurrentState == filter.Status);
        }

        return query;
    }

    private static bool Matches(SagaRecordEntity row, AdminMessageFilter filter) {
        if(filter.NewerThanUtc is { } newer && row.UpdatedAtUtc < newer) {
            return false;
        }

        if(filter.OlderThanUtc is { } older && row.UpdatedAtUtc > older) {
            return false;
        }

        return true;
    }

    private static AdminMessageSummary ToSummary(SagaRecordEntity row) {
        return new AdminMessageSummary(
            row.SagaId,
            "saga",
            SimplifyTypeName(row.StateType),
            null,
            row.CurrentState,
            row.UpdatedAtUtc,
            0,
            null,
            null,
            row.Progress.Length > 256 ? row.Progress[..256] : row.Progress,
            AdminHeaderRedaction.Redact(null));
    }

    private static string SimplifyTypeName(string typeName) {
        if(string.IsNullOrWhiteSpace(typeName)) {
            return string.Empty;
        }

        var comma = typeName.IndexOf(',');
        var simple = comma >= 0 ? typeName[..comma] : typeName;
        var dot = simple.LastIndexOf('.');

        return dot >= 0 ? simple[(dot + 1)..] : simple;
    }

    private async Task WriteAuditAsync(AdminAuditRecord record, CancellationToken cancellationToken) {
        var sink = _services.GetService<IAdminAuditSink>();
        if(sink is null) {
            return;
        }

        try {
            await sink.WriteAsync(record, cancellationToken).ConfigureAwait(false);
        }
        catch {
            // Audit must never mask the operation result.
        }
    }
}
