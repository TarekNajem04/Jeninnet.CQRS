//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//
using System.Text.Json;
using Jeninnet.CQRS.Diagnostics.Schema;
using Jeninnet.CQRS.Schema;

namespace Jeninnet.CQRS.Cli;

/// <summary>Schema manifest export and compatibility commands.</summary>
public static class SchemaCommands {
    private static readonly JsonSerializerOptions _json = new() {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };

    /// <summary>Runs a schema export or check command.</summary>
    /// <param name="options">The parsed command-line options.</param>
    /// <param name="output">The standard output writer.</param>
    /// <param name="error">The standard error writer.</param>
    /// <returns>The process exit code.</returns>
    public static int Run(CliOptions options, TextWriter output, TextWriter error) {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(output);
        ArgumentNullException.ThrowIfNull(error);

        if(string.IsNullOrWhiteSpace(options.AssemblyPath)) {
            throw new CliUsageException("--assembly <path> is required for schema commands.");
        }

        var inspection = AssemblyInspector.Inspect(options.AssemblyPath);
        var types = SelectTypes(inspection, options);
        var manifest = MessageSchemaGenerator.Generate(inspection.Assembly, types);

        if(manifest.Messages.Count == 0) {
            error.WriteLine("schema: no message contracts were discovered.");
            return 1;
        }

        var operation = options.Arguments.Count > 0
            ? options.Arguments[0].ToLowerInvariant()
            : "export";

        return operation switch {
            "export" => Export(options, manifest, output),
            "check" or "diff" => Check(options, manifest, output),
            _ => throw new CliUsageException("schema supports export, check, or diff."),
        };
    }

    private static int Export(CliOptions options, MessageSchemaManifest manifest, TextWriter output) {
        var format = options.Values.TryGetValue("format", out var configuredFormat)
            ? configuredFormat.ToLowerInvariant()
            : "manifest";

        var text = format switch {
            "manifest" => MessageSchemaJson.Write(manifest),
            "json-schema" or "jsonschema" => MessageSchemaJsonSchema.Write(manifest),
            "openapi" => MessageSchemaOpenApi.Write(manifest),
            _ => throw new CliUsageException("--format must be manifest, json-schema, or openapi."),
        };

        if(!options.Values.TryGetValue("output", out var outputPath) || string.IsNullOrWhiteSpace(outputPath)) {
            output.Write(text);

            return 0;
        }

        var fullPath = Path.GetFullPath(outputPath);
        var directory = Path.GetDirectoryName(fullPath);
        if(!string.IsNullOrEmpty(directory)) {
            Directory.CreateDirectory(directory);
        }

        File.WriteAllText(fullPath, text);

        if(options.Json) {
            WriteJson(output, new {
                command = "schema",
                operation = "export",
                schemaVersion = MessageSchemaManifest.CurrentSchemaVersion,
                format,
                messages = manifest.Messages.Count,
                output = fullPath,
            });
        } else {
            output.WriteLine($"schema: wrote {manifest.Messages.Count} message(s) to {fullPath}");
        }

        return 0;
    }

    private static int Check(CliOptions options, MessageSchemaManifest manifest, TextWriter output) {
        if(!options.Values.TryGetValue("baseline", out var baselinePath) || string.IsNullOrWhiteSpace(baselinePath)) {
            throw new CliUsageException("schema check requires --baseline <manifest.json>.");
        }

        var baseline = MessageSchemaJson.Read(File.ReadAllText(baselinePath));
        var report = MessageSchemaCompatibility.Check(baseline, manifest);

        if(options.Json) {
            WriteJson(output, new {
                command = "schema",
                operation = "check",
                schemaVersion = MessageSchemaManifest.CurrentSchemaVersion,
                compatible = report.IsCompatible,
                breaking = report.Breaking,
                compatibleChanges = report.Compatible,
                warnings = report.Warnings,
            });
        } else {
            output.WriteLine(report.ToText());
        }

        return report.IsCompatible ? 0 : 1;
    }

    private static IEnumerable<Type> SelectTypes(AssemblyInspection inspection, CliOptions options) {
        if(!options.Values.TryGetValue("type", out var typeName) || string.IsNullOrWhiteSpace(typeName)) {
            return inspection.Types;
        }

        var selected = inspection.Types
            .Where(type => AssemblyInspector.NamesMatch(type, typeName))
            .ToArray();

        if(selected.Length == 0) {
            throw new CliUsageException($"No message contract matches --type '{typeName}'.");
        }

        return selected;
    }

    private static void WriteJson(TextWriter output, object value) =>
        output.WriteLine(JsonSerializer.Serialize(value, _json));
}
