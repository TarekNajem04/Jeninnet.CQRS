//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//
using Jeninnet.CQRS.Durability.EntityFrameworkCore;

namespace Jeninnet.CQRS.Idempotency.EntityFrameworkCore;

/// <summary>
/// Applies versioned SQL schema scripts and validates the stored schema version for
/// <see cref="IdempotencyDbContext"/>. Automatic migration is opt-in; production hosts should run
/// <see cref="MigrateAsync"/> during deployment.
/// </summary>
/// <remarks>
/// SQL scripts are embedded resources under <c>Schema/</c>. Versioned migration supports SQL
/// Server/Azure SQL and SQLite; other relational providers must apply the scripts manually or use
/// <c>EnsureCreated</c> for development. Fresh databases are created from the EF model. Existing
/// databases that predate versioning apply the idempotent upgrade scripts and are stamped when the
/// operator confirms the schema matches the current model.
/// </remarks>
public sealed class IdempotencySchemaManager {
    private readonly EfDurabilitySchemaManager<IdempotencyDbContext> _engine;

    /// <summary>Initializes a new instance of the <see cref="IdempotencySchemaManager"/> class.</summary>
    public IdempotencySchemaManager(IDbContextFactory<IdempotencyDbContext> factory, TimeProvider? clock = null) {
        _engine = new EfDurabilitySchemaManager<IdempotencyDbContext>(
            factory,
            clock,
            new DurabilitySchemaDefinition<IdempotencyDbContext>(
                DurabilitySchema.Component,
                DurabilitySchema.CurrentVersion,
                nameof(IdempotencySchemaManager),
                "Records",
                typeof(IdempotencySchemaManager).Assembly,
                typeof(IdempotencySchemaManager).Namespace!,
                StampAsync,
                ReadVersionAsync));
    }

    /// <summary>Applies pending migrations or stamps a matching existing schema.</summary>
    public Task MigrateAsync(DurabilitySchemaOptions? options = null, CancellationToken cancellationToken = default) =>
        _engine.MigrateAsync(options?.StampCurrentVersionWhenMissing ?? true, cancellationToken);

    /// <summary>Validates that the database schema version matches this package.</summary>
    public Task ValidateAsync(CancellationToken cancellationToken = default) =>
        _engine.ValidateAsync(cancellationToken);

    private async Task StampAsync(IdempotencyDbContext db, int version, CancellationToken cancellationToken) {
        var existing = await db.SchemaVersions
            .FirstOrDefaultAsync(record => record.Component == DurabilitySchema.Component, cancellationToken)
            .ConfigureAwait(false);

        if(existing is null) {
            db.SchemaVersions.Add(new SchemaVersionRecord {
                Component = DurabilitySchema.Component,
                Version = version,
                AppliedAtUtc = _engine.UtcNow,
            });
        } else {
            existing.Version = version;
            existing.AppliedAtUtc = _engine.UtcNow;
        }

        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }

    private static async Task<int?> ReadVersionAsync(IdempotencyDbContext db, CancellationToken cancellationToken) {
        var record = await db.SchemaVersions.AsNoTracking()
            .FirstOrDefaultAsync(entry => entry.Component == DurabilitySchema.Component, cancellationToken)
            .ConfigureAwait(false);

        return record?.Version;
    }
}
