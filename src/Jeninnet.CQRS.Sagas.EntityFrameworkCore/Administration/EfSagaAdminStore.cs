//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//

namespace Jeninnet.CQRS.Sagas.EntityFrameworkCore.Administration;

/// <summary>EF Core admin operations for saga rows.</summary>
public sealed class EfSagaAdminStore(
    IDbContextFactory<SagaDbContext> contextFactory,
    IServiceProvider services,
    ITenantContext? tenant = null) : ISagaAdminStore {
    private readonly IDbContextFactory<SagaDbContext> _contextFactory = contextFactory ?? throw new ArgumentNullException(nameof(contextFactory));
    private readonly IServiceProvider _services = services ?? throw new ArgumentNullException(nameof(services));
    private readonly ITenantContext? _tenant = tenant;

    private string CurrentTenantId => _tenant?.Current ?? string.Empty;

    /// <inheritdoc />
    public async Task<IReadOnlyList<AdminMessageSummary>> ListAsync(AdminMessageFilter filter, CancellationToken cancellationToken = default) {
        ArgumentNullException.ThrowIfNull(filter);

        await using var db = await _contextFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        var ambientTenant = CurrentTenantId;
        var tenantId = string.IsNullOrEmpty(ambientTenant)
            ? filter.TenantId ?? string.Empty
            : ambientTenant;
        var query = BuildQuery(db, filter, tenantId);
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
        var resolved = _services.GetService<ISagaAdminCatalog>()?.ResolveStateType(stateType) ?? stateType;
        var tenantId = CurrentTenantId;
        var row = await db.Sagas
            .AsNoTracking()
            .FirstOrDefaultAsync(row => row.TenantId == tenantId && row.StateType == resolved && row.SagaId == sagaId, cancellationToken)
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

        var terminate = _services.GetService<ISagaAdminCatalog>()?
            .GetActions(stateType)
            .FirstOrDefault(static action => action.Kind == SagaOperationalActionKind.Terminate);

        if(terminate is null) {
            return new AdminOperationResult(sagaId, false, "The saga machine declares no terminate action.");
        }

        var result = await ExecuteActionAsync(actor, stateType, sagaId, terminate.Name, cancellationToken).ConfigureAwait(false);

        return new AdminOperationResult(sagaId, result.Executed, result.Error);
    }

    /// <inheritdoc />
    public async Task<SagaActionExecutionResult> ExecuteActionAsync(
        string actor,
        string stateType,
        string sagaId,
        string action,
        CancellationToken cancellationToken = default) {
        ArgumentNullException.ThrowIfNull(actor);
        ArgumentNullException.ThrowIfNull(stateType);
        ArgumentNullException.ThrowIfNull(sagaId);
        ArgumentNullException.ThrowIfNull(action);

        var executor = _services.GetService<ISagaActionExecutor>()
            ?? throw new InvalidOperationException("Saga operational actions are not registered. Add AddCqrsSagas<T>() to the host.");

        return await executor.ExecuteAsync(actor, stateType, sagaId, action, cancellationToken).ConfigureAwait(false);
    }

    private static IQueryable<SagaRecordEntity> BuildQuery(SagaDbContext db, AdminMessageFilter filter, string tenantId) {
        var query = db.Sagas.Where(row => row.TenantId == tenantId);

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
            row.TenantId,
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
}
