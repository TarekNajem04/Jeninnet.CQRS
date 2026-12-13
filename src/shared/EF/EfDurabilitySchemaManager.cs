//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//
namespace Jeninnet.CQRS.Durability.EntityFrameworkCore;

/// <summary>
/// Shared versioned-schema engine for the EF durability packages. Each package supplies its
/// component name, current version, embedded script location, known table probe, and the two
/// context-specific version operations.
/// </summary>
internal sealed class EfDurabilitySchemaManager<TContext, TVersionRecord>
    where TContext : DbContext
    where TVersionRecord : class, ISchemaVersionRecord, new() {
    private readonly IDbContextFactory<TContext> _factory;
    private readonly TimeProvider _clock;
    private readonly DurabilitySchemaDefinition<TContext> _definition;

    internal EfDurabilitySchemaManager(
        IDbContextFactory<TContext> factory,
        TimeProvider? clock,
        DurabilitySchemaDefinition<TContext> definition) {
        _factory = factory ?? throw new ArgumentNullException(nameof(factory));
        _clock = clock ?? TimeProvider.System;
        _definition = definition ?? throw new ArgumentNullException(nameof(definition));
    }

    internal DateTimeOffset UtcNow => _clock.GetUtcNow();

    internal async Task MigrateAsync(bool stampCurrentVersionWhenMissing, CancellationToken cancellationToken) {
        await using var db = await _factory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);

        // Non-relational providers have no SQL migration path; use the EF model.
        if(!db.Database.IsRelational()) {
            await db.Database.EnsureCreatedAsync(cancellationToken).ConfigureAwait(false);
            return;
        }

        EnsureSupportedProvider(db);
        var current = await ReadVersionSafeAsync(db, cancellationToken).ConfigureAwait(false);

        if(current is null) {
            await CreateMissingVersionSchemaAsync(db, stampCurrentVersionWhenMissing, cancellationToken).ConfigureAwait(false);
            return;
        }

        if(current.Value > _definition.CurrentVersion) {
            throw new InvalidOperationException(NewerVersionMessage(current.Value));
        }

        if(IsSqlServer(db)) {
            foreach(var script in LoadScripts().Where(script => script.Kind == ScriptKind.Upgrade && script.Version > current.Value && script.Version <= _definition.CurrentVersion)) {
                await ExecuteScriptAsync(db, script.Sql, cancellationToken).ConfigureAwait(false);
                await StampAsync(db, script.Version, cancellationToken).ConfigureAwait(false);
            }
        } else {
            // Non-SQLServer relational providers: no T-SQL upgrade scripts; stamp to current when
            // the operator has brought the schema in line with the model (or uses EnsureCreated).
            await StampAsync(db, _definition.CurrentVersion, cancellationToken).ConfigureAwait(false);
        }
    }

    internal async Task ValidateAsync(CancellationToken cancellationToken) {
        await using var db = await _factory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        if(!db.Database.IsRelational()) {
            return;
        }

        EnsureSupportedProvider(db);
        var current = await ReadVersionSafeAsync(db, cancellationToken).ConfigureAwait(false);

        if(current is null) {
            throw new InvalidOperationException(MissingVersionMessage());
        }

        if(current.Value < _definition.CurrentVersion) {
            throw new InvalidOperationException(OlderVersionMessage(current.Value));
        }

        if(current.Value > _definition.CurrentVersion) {
            throw new InvalidOperationException(NewerVersionMessage(current.Value));
        }
    }

    private async Task CreateMissingVersionSchemaAsync(TContext db, bool stampCurrentVersionWhenMissing, CancellationToken cancellationToken) {
        if(await HasKnownTablesAsync(db, cancellationToken).ConfigureAwait(false)) {
            if(!stampCurrentVersionWhenMissing) {
                throw new InvalidOperationException(MissingVersionMessage());
            }

            await EnsureVersionTableAsync(db, cancellationToken).ConfigureAwait(false);

            // Existing schema predates versioning (EnsureCreated/manual SQL). Apply idempotent
            // upgrade scripts only for SQL Server/Azure SQL; the shipped scripts are T-SQL.
            if(IsSqlServer(db)) {
                foreach(var script in LoadScripts().Where(script => script.Kind == ScriptKind.Upgrade && script.Version <= _definition.CurrentVersion)) {
                    await ExecuteScriptAsync(db, script.Sql, cancellationToken).ConfigureAwait(false);
                }
            }

            await StampAsync(db, _definition.CurrentVersion, cancellationToken).ConfigureAwait(false);
            return;
        }

        await CreateCurrentSchemaAsync(db, cancellationToken).ConfigureAwait(false);
        await StampAsync(db, _definition.CurrentVersion, cancellationToken).ConfigureAwait(false);
    }

    private static async Task CreateCurrentSchemaAsync(TContext db, CancellationToken cancellationToken) {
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
        var builder = new StringBuilder();
        using var reader = new StringReader(sql);
        string? line;

        while((line = reader.ReadLine()) is not null) {
            if(line.Trim().Equals("GO", StringComparison.OrdinalIgnoreCase)) {
                var batch = builder.ToString().Trim();
                if(batch.Length > 0) {
                    yield return batch;
                }

                builder.Clear();
                continue;
            }

            builder.AppendLine(line);
        }

        var last = builder.ToString().Trim();
        if(last.Length > 0) {
            yield return last;
        }
    }

    private async Task StampAsync(TContext db, int version, CancellationToken cancellationToken) {
        var set = db.Set<TVersionRecord>();
        var existing = await set
            .FirstOrDefaultAsync(record => record.Component == _definition.Component, cancellationToken)
            .ConfigureAwait(false);

        if(existing is null) {
            set.Add(new TVersionRecord {
                Component = _definition.Component,
                Version = version,
                AppliedAtUtc = _clock.GetUtcNow(),
            });
        } else {
            existing.Version = version;
            existing.AppliedAtUtc = _clock.GetUtcNow();
        }

        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }

    private async Task<int?> ReadVersionAsync(TContext db, CancellationToken cancellationToken) {
        var record = await db.Set<TVersionRecord>().AsNoTracking()
            .FirstOrDefaultAsync(entry => entry.Component == _definition.Component, cancellationToken)
            .ConfigureAwait(false);

        return record?.Version;
    }

    private async Task<int?> ReadVersionSafeAsync(TContext db, CancellationToken cancellationToken) {
        try {
            // Version table may not exist yet on a fresh database.
            if(!await VersionTableExistsAsync(db, cancellationToken).ConfigureAwait(false)) {
                return null;
            }

            return await ReadVersionAsync(db, cancellationToken).ConfigureAwait(false);
        }
        catch(DbException) {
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

    private static async Task EnsureVersionTableAsync(DbContext db, CancellationToken cancellationToken) {
        if(IsSqlServer(db)) {
            const string sql = """
IF OBJECT_ID(N'dbo.__CqrsSchemaVersions', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.__CqrsSchemaVersions (
        Component NVARCHAR(256) NOT NULL CONSTRAINT PK___CqrsSchemaVersions PRIMARY KEY,
        [Version] INT NOT NULL,
        AppliedAtUtc DATETIMEOFFSET NOT NULL
    );
END
""";
            await db.Database.ExecuteSqlRawAsync(sql, cancellationToken).ConfigureAwait(false);
            return;
        }

        // SQLite/other relational providers: portable DDL for an existing DB that predates versioning.
        const string portable = "CREATE TABLE IF NOT EXISTS \"__CqrsSchemaVersions\" (\"Component\" TEXT NOT NULL CONSTRAINT \"PK___CqrsSchemaVersions\" PRIMARY KEY, \"Version\" INTEGER NOT NULL, \"AppliedAtUtc\" TEXT NOT NULL);";
        await db.Database.ExecuteSqlRawAsync(portable, cancellationToken).ConfigureAwait(false);
    }

    private async Task<bool> HasKnownTablesAsync(DbContext db, CancellationToken cancellationToken) {
        var connection = db.Database.GetDbConnection();
        var shouldClose = connection.State != System.Data.ConnectionState.Open;
        if(shouldClose) {
            await connection.OpenAsync(cancellationToken).ConfigureAwait(false);
        }

        try {
            await using var command = connection.CreateCommand();
            command.CommandText = IsSqlServer(db)
                ? $"SELECT CASE WHEN OBJECT_ID(N'dbo.{_definition.KnownTableName}', N'U') IS NULL THEN 0 ELSE 1 END"
                : $"SELECT CASE WHEN EXISTS (SELECT 1 FROM sqlite_master WHERE type='table' AND name='{_definition.KnownTableName}') THEN 1 ELSE 0 END";
            var value = await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false);

            return Convert.ToInt32(value, System.Globalization.CultureInfo.InvariantCulture) == 1;
        }
        finally {
            if(shouldClose) {
                await connection.CloseAsync().ConfigureAwait(false);
            }
        }
    }

    private SchemaScript[] LoadScripts() {
        var prefix = _definition.ScriptNamespace + ".Schema.";
        return _definition.ScriptAssembly.GetManifestResourceNames()
            .Where(name => name.StartsWith(prefix, StringComparison.Ordinal) && name.EndsWith(".sql", StringComparison.Ordinal))
            .Select(name => {
                using var stream = _definition.ScriptAssembly.GetManifestResourceStream(name)
                    ?? throw new InvalidOperationException($"Missing embedded schema script '{name}'.");
                using var reader = new StreamReader(stream);
                var file = name[prefix.Length..];
                var kind = file.Contains(".upgrade.", StringComparison.OrdinalIgnoreCase)
                    ? ScriptKind.Upgrade
                    : ScriptKind.Baseline;

                return new SchemaScript(ParseVersion(file), kind, file, reader.ReadToEnd());
            })
            .OrderBy(static script => script.Version)
            .ThenBy(static script => script.Name, StringComparer.Ordinal)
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

    private string MissingVersionMessage() =>
        $"The {_definition.Component} database has no schema version row. Run {_definition.ManagerName}.MigrateAsync() or apply the SQL scripts in the package Schema folder before enabling validation.";

    private string OlderVersionMessage(int current) =>
        $"The {_definition.Component} database schema version is {current}, but this package expects {_definition.CurrentVersion}. Run {_definition.ManagerName}.MigrateAsync() or apply the newer SQL scripts in the package Schema folder.";

    private string NewerVersionMessage(int current) =>
        $"The {_definition.Component} database schema version is {current}, which is newer than this package supports ({_definition.CurrentVersion}). Upgrade the package or roll the database back to a compatible schema.";

    private enum ScriptKind {
        Baseline,
        Upgrade
    }

    private sealed record SchemaScript(int Version, ScriptKind Kind, string Name, string Sql);
}

/// <summary>Package-specific inputs for the shared schema engine.</summary>
internal sealed record DurabilitySchemaDefinition<TContext>(
    string Component,
    int CurrentVersion,
    string ManagerName,
    string KnownTableName,
    Assembly ScriptAssembly,
    string ScriptNamespace)
    where TContext : DbContext;
