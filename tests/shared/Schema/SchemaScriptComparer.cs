//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//
using System.Text.RegularExpressions;

namespace Jeninnet.CQRS.Testing.Schema;

/// <summary>
/// Compares the shape of an EF Core SQL Server create script with the hand-maintained baseline
/// script: tables, column types/lengths/nullability, and indexes.
/// </summary>
/// <remarks>
/// The comparison is deliberately structural. Defaults and constraint names may differ between an
/// EF-created and a script-created database, but a missing column, a wrong length, or a changed
/// nullability must fail the gate before the package ships.
/// </remarks>
internal static partial class SchemaScriptComparer {
    [GeneratedRegex(
        @"CREATE\s+TABLE\s+(?:IF\s+NOT\s+EXISTS\s+)?(?<name>(?:\[[^\]]+\]|""[^""]+""|[\w$#@]+)(?:\.(?:\[[^\]]+\]|""[^""]+""|[\w$#@]+))*)\s*\(",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex CreateTablePattern();

    [GeneratedRegex(
        @"CREATE\s+(?:UNIQUE\s+)?INDEX\s+(?<index>(?:\[[^\]]+\]|""[^""]+""|[\w$#@]+))\s+ON\s+(?<table>(?:\[[^\]]+\]|""[^""]+""|[\w$#@]+)(?:\.(?:\[[^\]]+\]|""[^""]+""|[\w$#@]+))*)\s*\(",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex CreateIndexPattern();

    // Table-level clauses are not columns; they follow a column list entry or close the statement.
    private static readonly HashSet<string> _nonColumnKeywords = new(StringComparer.OrdinalIgnoreCase) {
        "CONSTRAINT",
        "PRIMARY",
        "FOREIGN",
        "UNIQUE",
        "CHECK",
        "REFERENCES",
        "ON",
        "INDEX",
        "KEY",
    };

    /// <summary>Parses the table, column, and index shape from a create script.</summary>
    /// <param name="script">The SQL script to inspect.</param>
    /// <returns>The shape keyed by table name.</returns>
    public static SortedDictionary<string, TableShape> Parse(string script) {
        ArgumentNullException.ThrowIfNull(script);

        var tables = new SortedDictionary<string, TableShape>(StringComparer.OrdinalIgnoreCase);
        TableShape? currentTable = null;

        foreach(var rawLine in script.Split('\n')) {
            var line = rawLine.TrimEnd('\r');
            var trimmed = line.Trim();

            // Comment lines are documentation; they never define schema objects.
            if(trimmed.Length == 0 || trimmed.StartsWith("--", StringComparison.Ordinal)) {
                continue;
            }

            if(currentTable is null) {
                var tableMatch = CreateTablePattern().Match(line);
                if(tableMatch.Success) {
                    currentTable = GetOrAdd(tables, tableMatch.Groups["name"].Value);
                    continue;
                }

                var indexMatch = CreateIndexPattern().Match(line);
                if(indexMatch.Success) {
                    GetOrAdd(tables, indexMatch.Groups["table"].Value)
                        .Indexes
                        .Add(NormalizeIdentifier(indexMatch.Groups["index"].Value));
                }

                continue;
            }

            if(trimmed.StartsWith(')')) {
                currentTable = null;
                continue;
            }

            var definition = ParseColumn(trimmed);
            if(definition is null) {
                continue;
            }

            currentTable.Columns[definition.Value.Name] = definition.Value.Signature;
        }

        return tables;
    }

    /// <summary>Reports the differences between an EF model shape and a baseline script shape.</summary>
    /// <param name="model">The shape generated from the EF model.</param>
    /// <param name="baseline">The shape parsed from the baseline script.</param>
    /// <returns>One message per difference; empty when the shapes match.</returns>
    public static IReadOnlyList<string> Compare(
        IReadOnlyDictionary<string, TableShape> model,
        IReadOnlyDictionary<string, TableShape> baseline) {
        ArgumentNullException.ThrowIfNull(model);
        ArgumentNullException.ThrowIfNull(baseline);

        var differences = new List<string>();

        foreach(var (table, shape) in model) {
            if(!baseline.TryGetValue(table, out var scripted)) {
                differences.Add($"Table '{table}' is in the EF model but missing from the baseline script.");
                continue;
            }

            foreach(var (column, signature) in shape.Columns) {
                if(!scripted.Columns.TryGetValue(column, out var scriptedSignature)) {
                    differences.Add($"Column '{table}.{column}' is in the EF model but missing from the baseline script.");
                    continue;
                }

                if(!string.Equals(signature, scriptedSignature, StringComparison.Ordinal)) {
                    differences.Add(
                        $"Column '{table}.{column}' is '{signature}' in the EF model but '{scriptedSignature}' in the baseline script.");
                }
            }

            foreach(var column in scripted.Columns.Keys.Except(shape.Columns.Keys, StringComparer.OrdinalIgnoreCase)) {
                differences.Add($"Column '{table}.{column}' is in the baseline script but not in the EF model.");
            }

            foreach(var index in shape.Indexes.Except(scripted.Indexes, StringComparer.OrdinalIgnoreCase)) {
                differences.Add($"Index '{table}.{index}' is in the EF model but missing from the baseline script.");
            }

            foreach(var index in scripted.Indexes.Except(shape.Indexes, StringComparer.OrdinalIgnoreCase)) {
                differences.Add($"Index '{table}.{index}' is in the baseline script but not in the EF model.");
            }
        }

        foreach(var table in baseline.Keys.Except(model.Keys, StringComparer.OrdinalIgnoreCase)) {
            differences.Add($"Table '{table}' is in the baseline script but not in the EF model.");
        }

        return differences;
    }

    private static TableShape GetOrAdd(SortedDictionary<string, TableShape> tables, string rawName) {
        var name = NormalizeIdentifier(rawName);
        if(!tables.TryGetValue(name, out var shape)) {
            shape = new TableShape();
            tables[name] = shape;
        }

        return shape;
    }

    /// <summary>Reduces a possibly qualified, quoted identifier to its unqualified name.</summary>
    private static string NormalizeIdentifier(string identifier) {
        var lastSegment = identifier.Split('.')[^1];
        return lastSegment.Trim('[', ']', '"');
    }

    /// <summary>
    /// Parses one column definition into a canonical signature such as
    /// <c>nvarchar(128) not null</c> or <c>varbinary(max) null</c>.
    /// </summary>
    private static ColumnDefinition? ParseColumn(string line) {
        var tokens = line.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        if(tokens.Length < 2) {
            return null;
        }

        var name = tokens[0].Trim('[', ']', '"').TrimEnd(',');
        if(name.Length == 0 || _nonColumnKeywords.Contains(name)) {
            return null;
        }

        var type = tokens[1].TrimEnd(',');
        // Identity columns carry the seed after the type; it does not change the stored shape.
        var nullability = line.Contains("NOT NULL", StringComparison.OrdinalIgnoreCase)
            ? "not null"
            : "null";

        return new ColumnDefinition(name, $"{type.ToLowerInvariant()} {nullability}");
    }

    private readonly record struct ColumnDefinition(string Name, string Signature);

    /// <summary>The shape of one table in a create script.</summary>
    internal sealed class TableShape {
        /// <summary>Gets the column signatures keyed by column name.</summary>
        public Dictionary<string, string> Columns { get; } = new(StringComparer.OrdinalIgnoreCase);

        /// <summary>Gets the index names.</summary>
        public SortedSet<string> Indexes { get; } = new(StringComparer.OrdinalIgnoreCase);
    }
}
