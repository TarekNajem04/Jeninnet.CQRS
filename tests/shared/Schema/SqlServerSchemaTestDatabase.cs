//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace Jeninnet.CQRS.Testing.Schema;

/// <summary>
/// Creates a throwaway SQL Server database for schema tests. The tests are opt-in: set
/// <c>CQRS_SQLSERVER_CONNECTION</c> (for example the dev-container SQL Server) to run them.
/// </summary>
internal sealed class SqlServerSchemaTestDatabase : IAsyncDisposable {
    private const string EnvironmentVariable = "CQRS_SQLSERVER_CONNECTION";

    private SqlServerSchemaTestDatabase(string name, string connectionString) {
        Name = name;
        ConnectionString = connectionString;
    }

    /// <summary>Gets a value indicating whether a SQL Server connection string is configured.</summary>
    public static bool IsAvailable => !string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(EnvironmentVariable));

    /// <summary>Gets the throwaway database name.</summary>
    public string Name { get; }

    /// <summary>Gets the connection string for the throwaway database.</summary>
    public string ConnectionString { get; }

    /// <summary>Creates an empty database on the configured server.</summary>
    /// <param name="cancellationToken">Cancels the creation.</param>
    /// <returns>The database handle; dispose it to drop the database.</returns>
    public static async Task<SqlServerSchemaTestDatabase> CreateAsync(CancellationToken cancellationToken = default) {
        var configured = Environment.GetEnvironmentVariable(EnvironmentVariable);
        if(string.IsNullOrWhiteSpace(configured)) {
            throw new InvalidOperationException($"Set {EnvironmentVariable} to run the SQL Server schema tests.");
        }

        var name = "CqrsSchemaGate_" + Guid.NewGuid().ToString("N");
        var admin = new SqlConnectionStringBuilder(configured) { InitialCatalog = "master" };

        await using(var connection = new SqlConnection(admin.ConnectionString)) {
            await connection.OpenAsync(cancellationToken).ConfigureAwait(false);
            await using var command = connection.CreateCommand();
            command.CommandText = $"CREATE DATABASE [{name}];";
            await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
        }

        var target = new SqlConnectionStringBuilder(configured) { InitialCatalog = name };
        return new SqlServerSchemaTestDatabase(name, target.ConnectionString);
    }

    /// <summary>Executes a script batch by batch, splitting on <c>GO</c> lines like sqlcmd.</summary>
    /// <param name="db">The context whose connection runs the script.</param>
    /// <param name="script">The SQL script.</param>
    /// <param name="cancellationToken">Cancels execution.</param>
    public static async Task ExecuteScriptAsync(DbContext db, string script, CancellationToken cancellationToken = default) {
        ArgumentNullException.ThrowIfNull(db);
        ArgumentNullException.ThrowIfNull(script);

        var batch = new System.Text.StringBuilder();
        foreach(var rawLine in script.Split('\n')) {
            var line = rawLine.TrimEnd('\r');
            if(line.Trim().Equals("GO", StringComparison.OrdinalIgnoreCase)) {
                await ExecuteBatchAsync(db, batch, cancellationToken).ConfigureAwait(false);
                continue;
            }

            batch.AppendLine(line);
        }

        await ExecuteBatchAsync(db, batch, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async ValueTask DisposeAsync() {
        // The test may leave pooled connections open; clear them before forcing the database offline.
        SqlConnection.ClearAllPools();

        var configured = Environment.GetEnvironmentVariable(EnvironmentVariable);
        if(string.IsNullOrWhiteSpace(configured)) {
            return;
        }

        var admin = new SqlConnectionStringBuilder(configured) { InitialCatalog = "master" };
        await using var connection = new SqlConnection(admin.ConnectionString);
        await connection.OpenAsync().ConfigureAwait(false);
        await using var command = connection.CreateCommand();
        command.CommandText = $"""
IF DB_ID(N'{Name}') IS NOT NULL
BEGIN
    ALTER DATABASE [{Name}] SET SINGLE_USER WITH ROLLBACK IMMEDIATE;
    DROP DATABASE [{Name}];
END
""";
        await command.ExecuteNonQueryAsync().ConfigureAwait(false);
    }

    private static async Task ExecuteBatchAsync(DbContext db, System.Text.StringBuilder batch, CancellationToken cancellationToken) {
        var sql = batch.ToString().Trim();
        batch.Clear();
        if(sql.Length == 0) {
            return;
        }

        // Use the raw connection: EF's raw-SQL API parses braces as format placeholders and the
        // baseline contains DEFAULT N'{}' values.
        var connection = db.Database.GetDbConnection();
        var shouldClose = connection.State != System.Data.ConnectionState.Open;
        if(shouldClose) {
            await connection.OpenAsync(cancellationToken).ConfigureAwait(false);
        }

        try {
            await using var command = connection.CreateCommand();
            command.CommandText = sql;
            await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
        }
        finally {
            if(shouldClose) {
                await connection.CloseAsync().ConfigureAwait(false);
            }
        }
    }
}
