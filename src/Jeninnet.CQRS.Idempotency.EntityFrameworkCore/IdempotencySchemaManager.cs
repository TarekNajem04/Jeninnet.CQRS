
//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//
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
    private readonly IDbContextFactory<IdempotencyDbContext> _factory;
    private readonly TimeProvider _clock;

    /// <summary>Initializes a new instance of the <see cref="IdempotencySchemaManager"/> class.</summary>
    public IdempotencySchemaManager(IDbContextFactory<IdempotencyDbContext> factory, TimeProvider? clock = null) {
        _factory = factory ?? throw new ArgumentNullException(nameof(factory));
        _clock = clock ?? TimeProvider.System;
    }

    /// <summary>Applies pending migrations or stamps a matching existing schema.</summary>
    public async Task MigrateAsync(DurabilitySchemaOptions? options = null, CancellationToken cancellationToken = default) {
        options ??= new DurabilitySchemaOptions();
        await using var db = await _factory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);

        // Non-relational providers have no SQL migration path; use the EF model.
        if(!db.Database.IsRelational()) {
            await db.Database.EnsureCreatedAsync(cancellationToken).ConfigureAwait(false);
            return;
        }

        EnsureSupportedProvider(db);
        var current = await ReadVersionSafeAsync(db, cancellationToken).ConfigureAwait(false);

        if(current is null) {
            if(await HasKnownTablesAsync(db, cancellationToken).ConfigureAwait(false)) {
                if(!options.StampCurrentVersionWhenMissing) {
                    throw new InvalidOperationException(MissingVersionMessage());
                }

                await EnsureVersionTableAsync(db, cancellationToken).ConfigureAwait(false);

                // Existing schema predates versioning (EnsureCreated/manual SQL). Apply idempotent
                // upgrade scripts only for SQL Server/Azure SQL; the shipped scripts are T-SQL.
                if(IsSqlServer(db)) {
                    foreach(var script in LoadScripts().Where(static s => s.Kind == ScriptKind.Upgrade && s.Version <= DurabilitySchema.CurrentVersion)) {
                        await ExecuteScriptAsync(db, script.Sql, cancellationToken).ConfigureAwait(false);
                    }
                }

                await StampAsync(db, DurabilitySchema.CurrentVersion, cancellationToken).ConfigureAwait(false);
                return;
            }

            await CreateCurrentSchemaAsync(db, cancellationToken).ConfigureAwait(false);
            await StampAsync(db, DurabilitySchema.CurrentVersion, cancellationToken).ConfigureAwait(false);
            return;
        }

        if(current.Value > DurabilitySchema.CurrentVersion) {
            throw new InvalidOperationException(NewerVersionMessage(current.Value));
        }

        if(IsSqlServer(db)) {
            foreach(var script in LoadScripts().Where(s => s.Kind == ScriptKind.Upgrade && s.Version > current.Value && s.Version <= DurabilitySchema.CurrentVersion)) {
                await ExecuteScriptAsync(db, script.Sql, cancellationToken).ConfigureAwait(false);
                await StampAsync(db, script.Version, cancellationToken).ConfigureAwait(false);
            }
        } else {
            // Non-SQLServer relational providers: no T-SQL upgrade scripts; stamp to current when
            // the operator has brought the schema in line with the model (or uses EnsureCreated).
            await StampAsync(db, DurabilitySchema.CurrentVersion, cancellationToken).ConfigureAwait(false);
        }
    }

    /// <summary>Validates that the database schema version matches this package.</summary>
    public async Task ValidateAsync(CancellationToken cancellationToken = default) {
        await using var db = await _factory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        if(!db.Database.IsRelational()) {
            return;
        }

        EnsureSupportedProvider(db);
        var current = await ReadVersionSafeAsync(db, cancellationToken).ConfigureAwait(false);

        if(current is null) {
            throw new InvalidOperationException(MissingVersionMessage());
        }

        if(current.Value < DurabilitySchema.CurrentVersion) {
            throw new InvalidOperationException(OlderVersionMessage(current.Value));
        }

        if(current.Value > DurabilitySchema.CurrentVersion) {
            throw new InvalidOperationException(NewerVersionMessage(current.Value));
        }
    }

    private static async Task CreateCurrentSchemaAsync(IdempotencyDbContext db, CancellationToken cancellationToken) {
        // Fresh database: create the current model from the EF model so the schema matches entities
        // exactly. For SQL Server this uses the relational create script; upgrades from an existing
        // version use the versioned SQL scripts in Schema/.
        if(IsSqlServer(db)) {
            var script = db.Database.GenerateCreateScript();
            await ExecuteScriptAsync(db, script, cancellationToken).ConfigureAwait(false);
            return;
        }

        await db.Database.EnsureCreatedAsync(cancellationToken).ConfigureAwait(false);
    }

    private static bool IsSqlServer(DbContext db) =>
        string.Equals(db.Database.ProviderName, "Microsoft.EntityFrameworkCore.SqlServer", StringComparison.Ordinal);

    private static bool IsSqlite(DbContext db) =>
        string.Equals(db.Database.ProviderName, "Microsoft.EntityFrameworkCore.Sqlite", StringComparison.Ordinal);

    private static void EnsureSupportedProvider(DbContext db) {
        // The version probes and the shipped upgrade scripts are provider-specific. Fail loudly
        // instead of running SQLite probes against an unknown provider.
        if(IsSqlServer(db) || IsSqlite(db)) {
            return;
        }

        throw new NotSupportedException(
            $"Versioned schema migration is not supported for provider '{db.Database.ProviderName}'. " +
            "Apply the SQL Server scripts in the package Schema folder manually, or use EnsureCreated for a development database.");
    }

    private static async Task ExecuteScriptAsync(DbContext db, string sql, CancellationToken cancellationToken) {
        // Execute batches on the raw connection: EF's raw-SQL API parses braces as format
        // placeholders, and schema scripts legitimately contain values such as DEFAULT N'{}'.
        var connection = db.Database.GetDbConnection();
        var shouldClose = connection.State != System.Data.ConnectionState.Open;
        if(shouldClose) {
            await connection.OpenAsync(cancellationToken).ConfigureAwait(false);
        }

        try {
            foreach(var batch in SplitSqlBatches(sql)) {
                await using var command = connection.CreateCommand();
                command.CommandText = batch;
                await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
            }
        }
        finally {
            if(shouldClose) {
                await connection.CloseAsync().ConfigureAwait(false);
            }
        }
    }

    private static IEnumerable<string> SplitSqlBatches(string sql) {
        // Split on lines that contain only GO (case-insensitive), matching sqlcmd/SSMS behavior.
        var sb = new System.Text.StringBuilder();
        using var reader = new StringReader(sql);
        string? line;
        while((line = reader.ReadLine()) is not null) {
            if(line.Trim().Equals("GO", StringComparison.OrdinalIgnoreCase)) {
                var batch = sb.ToString().Trim();
                if(batch.Length > 0) {
                    yield return batch;
                }

                sb.Clear();
                continue;
            }

            sb.AppendLine(line);
        }

        var last = sb.ToString().Trim();
        if(last.Length > 0) {
            yield return last;
        }
    }

    private async Task StampAsync(IdempotencyDbContext db, int version, CancellationToken cancellationToken) {
        var existing = await db.SchemaVersions
            .FirstOrDefaultAsync(x => x.Component == DurabilitySchema.Component, cancellationToken)
            .ConfigureAwait(false);

        if(existing is null) {
            db.SchemaVersions.Add(new SchemaVersionRecord {
                Component = DurabilitySchema.Component,
                Version = version,
                AppliedAtUtc = _clock.GetUtcNow()
            });
        } else {
            existing.Version = version;
            existing.AppliedAtUtc = _clock.GetUtcNow();
        }

        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }

    private static async Task<int?> ReadVersionSafeAsync(IdempotencyDbContext db, CancellationToken cancellationToken) {
        try {
            // Version table may not exist yet on a fresh database.
            if(!await VersionTableExistsAsync(db, cancellationToken).ConfigureAwait(false)) {
                return null;
            }

            return await ReadVersionAsync(db, cancellationToken).ConfigureAwait(false);
        }
        catch(System.Data.Common.DbException) {
            // A missing or unreadable version table is reported as "no version" and migration decides.
            return null;
        }
    }

    private static async Task<bool> VersionTableExistsAsync(DbContext db, CancellationToken cancellationToken) {
        var connection = db.Database.GetDbConnection();
        var shouldClose = connection.State != System.Data.ConnectionState.Open;
        if(shouldClose) {
            await connection.OpenAsync(cancellationToken).ConfigureAwait(false);
        }

        try {
            await using var command = connection.CreateCommand();
            command.CommandText = IsSqlServer(db)
                ? "SELECT CASE WHEN OBJECT_ID(N'dbo.__CqrsSchemaVersions', N'U') IS NULL THEN 0 ELSE 1 END"
                : "SELECT CASE WHEN EXISTS (SELECT 1 FROM sqlite_master WHERE type='table' AND name='__CqrsSchemaVersions') THEN 1 ELSE 0 END";
            var value = await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false);
            return Convert.ToInt32(value, System.Globalization.CultureInfo.InvariantCulture) == 1;
        }
        finally {
            if(shouldClose) {
                await connection.CloseAsync().ConfigureAwait(false);
            }
        }
    }

    private static async Task<int?> ReadVersionAsync(IdempotencyDbContext db, CancellationToken cancellationToken) {
        var record = await db.SchemaVersions.AsNoTracking()
            .FirstOrDefaultAsync(x => x.Component == DurabilitySchema.Component, cancellationToken)
            .ConfigureAwait(false);
        return record?.Version;
    }

    private static async Task EnsureVersionTableAsync(DbContext db, CancellationToken cancellationToken) {
        if(IsSqlServer(db)) {
            const string sql = @"
IF OBJECT_ID(N'dbo.__CqrsSchemaVersions', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.__CqrsSchemaVersions (
        Component NVARCHAR(256) NOT NULL CONSTRAINT PK___CqrsSchemaVersions PRIMARY KEY,
        [Version] INT NOT NULL,
        AppliedAtUtc DATETIMEOFFSET NOT NULL
    );
END";
            await db.Database.ExecuteSqlRawAsync(sql, cancellationToken).ConfigureAwait(false);
            return;
        }

        // SQLite/other relational providers: portable DDL for an existing DB that predates versioning.
        const string portable = "CREATE TABLE IF NOT EXISTS \"__CqrsSchemaVersions\" (\"Component\" TEXT NOT NULL CONSTRAINT \"PK___CqrsSchemaVersions\" PRIMARY KEY, \"Version\" INTEGER NOT NULL, \"AppliedAtUtc\" TEXT NOT NULL);";
        await db.Database.ExecuteSqlRawAsync(portable, cancellationToken).ConfigureAwait(false);
    }

    private static async Task<bool> HasKnownTablesAsync(DbContext db, CancellationToken cancellationToken) {
        var connection = db.Database.GetDbConnection();
        var shouldClose = connection.State != System.Data.ConnectionState.Open;
        if(shouldClose) {
            await connection.OpenAsync(cancellationToken).ConfigureAwait(false);
        }

        try {
            await using var command = connection.CreateCommand();
            command.CommandText = IsSqlServer(db)
                ? "SELECT CASE WHEN OBJECT_ID(N'dbo.Records', N'U') IS NULL THEN 0 ELSE 1 END"
                : "SELECT CASE WHEN EXISTS (SELECT 1 FROM sqlite_master WHERE type='table' AND name='Records') THEN 1 ELSE 0 END";
            var value = await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false);
            return Convert.ToInt32(value, System.Globalization.CultureInfo.InvariantCulture) == 1;
        }
        finally {
            if(shouldClose) {
                await connection.CloseAsync().ConfigureAwait(false);
            }
        }
    }

    private static SchemaScript[] LoadScripts() {
        var assembly = typeof(IdempotencySchemaManager).Assembly;
        var prefix = typeof(IdempotencySchemaManager).Namespace + ".Schema.";
        return assembly.GetManifestResourceNames()
            .Where(n => n.StartsWith(prefix, StringComparison.Ordinal) && n.EndsWith(".sql", StringComparison.Ordinal))
            .Select(name => {
                using var stream = assembly.GetManifestResourceStream(name)
                    ?? throw new InvalidOperationException($"Missing embedded schema script '{name}'.");
                using var reader = new StreamReader(stream);
                var file = name[prefix.Length..];
                var kind = file.Contains(".upgrade.", StringComparison.OrdinalIgnoreCase)
                    ? ScriptKind.Upgrade
                    : ScriptKind.Baseline;
                return new SchemaScript(ParseVersion(file), kind, file, reader.ReadToEnd());
            })
            .OrderBy(s => s.Version)
            .ThenBy(s => s.Name, StringComparer.Ordinal)
            .ToArray();
    }

    private static int ParseVersion(string fileName) {
        // Script names are gated by scripts/check-schema-migrations.ps1: ####.baseline.sql or
        // ####.upgrade.<name>.sql.
        var leading = new string(fileName.TakeWhile(char.IsDigit).ToArray());
        if(leading.Length > 0) {
            return int.Parse(leading, System.Globalization.CultureInfo.InvariantCulture);
        }

        var digits = new string(fileName.Where(char.IsDigit).ToArray());
        return digits.Length == 0 ? 0 : int.Parse(digits, System.Globalization.CultureInfo.InvariantCulture);
    }

    private static string MissingVersionMessage() =>
        $"The {DurabilitySchema.Component} database has no schema version row. Run IdempotencySchemaManager.MigrateAsync() or apply the SQL scripts in the package Schema folder before enabling validation.";

    private static string OlderVersionMessage(int current) =>
        $"The {DurabilitySchema.Component} database schema version is {current}, but this package expects {DurabilitySchema.CurrentVersion}. Run IdempotencySchemaManager.MigrateAsync() or apply the newer SQL scripts in the package Schema folder.";

    private static string NewerVersionMessage(int current) =>
        $"The {DurabilitySchema.Component} database schema version is {current}, which is newer than this package supports ({DurabilitySchema.CurrentVersion}). Upgrade the package or roll the database back to a compatible schema.";

    private enum ScriptKind {
        Baseline,
        Upgrade
    }

    private sealed record SchemaScript(int Version, ScriptKind Kind, string Name, string Sql);
}
