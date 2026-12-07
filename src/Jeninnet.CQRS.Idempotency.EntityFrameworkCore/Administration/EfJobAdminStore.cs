//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//

namespace Jeninnet.CQRS.Idempotency.EntityFrameworkCore.Administration;

/// <summary>Read-only EF Core operations for background-job rows.</summary>
public sealed class EfJobAdminStore(
    IDbContextFactory<IdempotencyDbContext> contextFactory) : IJobAdminStore {
    private readonly IDbContextFactory<IdempotencyDbContext> _contextFactory = contextFactory ?? throw new ArgumentNullException(nameof(contextFactory));

    /// <inheritdoc />
    public async Task<IReadOnlyList<AdminMessageSummary>> ListAsync(AdminMessageFilter filter, CancellationToken cancellationToken = default) {
        ArgumentNullException.ThrowIfNull(filter);

        await using var db = await _contextFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        var query = db.Jobs.AsNoTracking();

        if(!string.IsNullOrWhiteSpace(filter.TenantId)) {
            query = query.Where(row => row.TenantId == filter.TenantId);
        }

        if(!string.IsNullOrWhiteSpace(filter.MessageType)) {
            query = query.Where(row => row.JobType.Contains(filter.MessageType));
        }

        if(!string.IsNullOrWhiteSpace(filter.Status)) {
            if(!Enum.TryParse<JobStatus>(filter.Status, ignoreCase: true, out var status)) {
                return [];
            }

            query = query.Where(row => row.Status == (int)status);
        }

        var candidates = await query.ToListAsync(cancellationToken).ConfigureAwait(false);
        var rows = candidates
            .Where(row => Matches(row, filter))
            .OrderByDescending(static row => row.UpdatedAtUtc)
            .Skip(AdminStoreSupport.ClampOffset(filter.Offset))
            .Take(AdminStoreSupport.ClampLimit(filter.Limit))
            .Select(static row => ToSummary(row))
            .ToList();

        return rows;
    }

    /// <inheritdoc />
    public async Task<AdminMessageDetails?> GetAsync(string jobId, CancellationToken cancellationToken = default) {
        ArgumentException.ThrowIfNullOrWhiteSpace(jobId);

        await using var db = await _contextFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        var row = await db.Jobs
            .AsNoTracking()
            .FirstOrDefaultAsync(item => item.JobId == jobId, cancellationToken)
            .ConfigureAwait(false);

        return row is null
            ? null
            : new AdminMessageDetails(ToSummary(row), PayloadText.Encode(row.Payload));
    }

    private static bool Matches(JobRecordEntity row, AdminMessageFilter filter) {
        if(filter.NewerThanUtc is { } newer && row.UpdatedAtUtc < newer) {
            return false;
        }

        if(filter.OlderThanUtc is { } older && row.UpdatedAtUtc > older) {
            return false;
        }

        return true;
    }

    private static AdminMessageSummary ToSummary(JobRecordEntity row) =>
        new(
            row.JobId,
            "jobs",
            AdminStoreSupport.SimplifyTypeName(row.JobType),
            string.IsNullOrEmpty(row.TenantId) ? null : row.TenantId,
            ((JobStatus)row.Status).ToString().ToLowerInvariant(),
            row.UpdatedAtUtc,
            row.Attempts,
            row.LastErrorType,
            row.LastErrorMessage);
}
