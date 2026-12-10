//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//

namespace Jeninnet.CQRS.Cli;

/// <summary>Schema manifest export and compatibility commands.</summary>
public static class SchemaCommands {
    private static readonly JsonSerializerOptions _json = new() {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };
    private const string ExportOperation = "export";
    private const string AsyncApiFormat = "asyncapi";
    private const string SchemaCommand = "schema";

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
        var types = SelectTypes(inspection, options).ToArray();
        var manifest = MessageSchemaGenerator.Generate(inspection.Assembly, types);

        if(manifest.Messages.Count == 0) {
            error.WriteLine("schema: no message contracts were discovered.");
            return 1;
        }

        var operation = options.Arguments.Count > 0
            ? options.Arguments[0].ToLowerInvariant()
            : ExportOperation;

        return operation switch {
            ExportOperation => Export(options, manifest, types, output),
            "check" or "diff" => Check(options, manifest, types, output),
            _ => throw new CliUsageException("schema supports export, check, or diff."),
        };
    }

    private static int Export(CliOptions options, MessageSchemaManifest manifest, IEnumerable<Type> types, TextWriter output) {
        var format = options.Values.TryGetValue("format", out var configuredFormat)
            ? configuredFormat.ToLowerInvariant()
            : "manifest";

        var text = format switch {
            "manifest" => MessageSchemaJson.Write(manifest),
            "json-schema" or "jsonschema" => MessageSchemaJsonSchema.Write(manifest),
            "openapi" => MessageSchemaOpenApi.Write(manifest),
            AsyncApiFormat or "async-api" => WriteAsyncApi(options, manifest, types),
            _ => throw new CliUsageException("--format must be manifest, json-schema, openapi, or asyncapi."),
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
            if(format is AsyncApiFormat or "async-api") {
                WriteJson(output, new {
                    command = SchemaCommand,
                    operation = ExportOperation,
                    schemaVersion = MessageSchemaManifest.CurrentSchemaVersion,
                    format = AsyncApiFormat,
                    messages = manifest.Messages.Count,
                    channels = manifest.Messages.Count,
                    operations = manifest.Messages.Count,
                    output = fullPath,
                });
            } else {
                WriteJson(output, new {
                    command = SchemaCommand,
                    operation = ExportOperation,
                    schemaVersion = MessageSchemaManifest.CurrentSchemaVersion,
                    format,
                    messages = manifest.Messages.Count,
                    output = fullPath,
                });
            }
        } else {
            output.WriteLine($"schema: wrote {manifest.Messages.Count} message(s) to {fullPath}");
        }

        return 0;
    }

    private static int Check(CliOptions options, MessageSchemaManifest manifest, IEnumerable<Type> types, TextWriter output) {
        if(!options.Values.TryGetValue("baseline", out var baselinePath) || string.IsNullOrWhiteSpace(baselinePath)) {
            throw new CliUsageException("schema check requires --baseline <manifest-or-asyncapi.json>.");
        }

        if(options.Values.TryGetValue("format", out var configuredFormat) &&
           (string.Equals(configuredFormat, AsyncApiFormat, StringComparison.OrdinalIgnoreCase) ||
            string.Equals(configuredFormat, "async-api", StringComparison.OrdinalIgnoreCase))) {
            return CheckAsyncApi(options, manifest, types, baselinePath, output);
        }

        var baseline = MessageSchemaJson.Read(File.ReadAllText(baselinePath));
        var report = MessageSchemaCompatibility.Check(baseline, manifest);

        if(options.Json) {
            WriteJson(output, new {
                command = SchemaCommand,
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

    private static string WriteAsyncApi(CliOptions options, MessageSchemaManifest manifest, IEnumerable<Type> types) {
        var convention = new TransportNamingConvention(Value(options, "prefix") ?? "cqrs");
        var routes = new Dictionary<string, AsyncApiMessageRoute>(StringComparer.Ordinal);

        foreach(var type in types) {
            var fullName = type.FullName;

            if(fullName is null) {
                continue;
            }

            var topology = convention.Describe(type);
            var role = typeof(IEvent).IsAssignableFrom(type)
                ? AsyncApiMessageRole.Send
                : AsyncApiMessageRole.Receive;

            routes[fullName] = new AsyncApiMessageRoute(
                role is AsyncApiMessageRole.Send ? topology.Topic : topology.Queue,
                role);
        }

        return MessageSchemaAsyncApi.Write(manifest, new AsyncApiExportOptions {
            Title = Value(options, "title") ?? "Jeninnet CQRS application",
            Version = Value(options, "api-version") ?? "1.0.0",
            Routes = routes,
        });
    }

    private static int CheckAsyncApi(
        CliOptions options,
        MessageSchemaManifest manifest,
        IEnumerable<Type> types,
        string baselinePath,
        TextWriter output) {
        var current = WriteAsyncApi(options, manifest, types);
        var baseline = File.ReadAllText(baselinePath).Replace("\r\n", "\n").TrimEnd() + "\n";
        var compatible = string.Equals(current, baseline, StringComparison.Ordinal);

        if(options.Json) {
            WriteJson(output, new {
                command = SchemaCommand,
                operation = "check",
                schemaVersion = MessageSchemaManifest.CurrentSchemaVersion,
                format = AsyncApiFormat,
                compatible,
            });
        } else {
            output.WriteLine(compatible ? "asyncapi-check: compatible" : "asyncapi-check: incompatible");
        }

        return compatible ? 0 : 1;
    }

    private static string? Value(CliOptions options, string name) =>
        options.Values.TryGetValue(name, out var value) && !string.IsNullOrWhiteSpace(value)
            ? value
            : null;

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
