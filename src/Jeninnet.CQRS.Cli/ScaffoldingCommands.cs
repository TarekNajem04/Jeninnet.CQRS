//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//

namespace Jeninnet.CQRS.Cli;

/// <summary>Scaffolds commands, queries, endpoints, sagas, and transport tests.</summary>
public static partial class ScaffoldingCommands {
    private static readonly JsonSerializerOptions _json = new() {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };

    [GeneratedRegex("^[A-Za-z_][A-Za-z0-9_]*$")]
    private static partial Regex IdentifierPattern();

    private static readonly Regex _identifier = IdentifierPattern();

    /// <summary>Runs the scaffold command.</summary>
    public static int Run(CliOptions options, TextWriter output, TextWriter error) {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(output);
        ArgumentNullException.ThrowIfNull(error);

        var kind = (options.Arguments.Count > 0 ? options.Arguments[0] : null)?.ToLowerInvariant()
            ?? throw new CliUsageException("new requires a kind: command, query, endpoint, saga, or transport-test.");
        var name = Value(options, "name") ?? (options.Arguments.Count > 1 ? options.Arguments[1] : null)
            ?? throw new CliUsageException("new requires --name <name>.");
        if(!_identifier.IsMatch(name)) {
            throw new CliUsageException($"'{name}' is not a valid C# identifier.");
        }

        var namespaceName = Value(options, "namespace") ?? "Jeninnet.CQRS.Features";
        var outputDirectory = Path.GetFullPath(Value(options, "output") ?? Directory.GetCurrentDirectory());
        var dryRun = options.Values.ContainsKey("dry-run");
        var force = options.Values.ContainsKey("force");
        var files = BuildFiles(kind, name, namespaceName).ToList();

        if(files.Count == 0) {
            throw new CliUsageException($"Unknown scaffold kind '{kind}'.");
        }

        if(!dryRun) {
            WriteFiles(files, outputDirectory, force);
        }

        PrintResult(options, output, new ScaffoldResult(kind, name, namespaceName, outputDirectory, dryRun, files));

        return 0;
    }

    private static void WriteFiles(IReadOnlyList<ScaffoldFile> files, string outputDirectory, bool force) {
        foreach(var file in files) {
            var path = Path.Combine(outputDirectory, file.RelativePath);
            if(File.Exists(path) && !force) {
                throw new InvalidOperationException($"'{path}' already exists. Pass --force to overwrite.");
            }
        }

        foreach(var file in files) {
            var path = Path.Combine(outputDirectory, file.RelativePath);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, file.Content);
        }
    }

    private static void PrintResult(CliOptions options, TextWriter output, ScaffoldResult result) {
        if(options.Json) {
            output.WriteLine(JsonSerializer.Serialize(new {
                command = "new",
                schemaVersion = 1,
                kind = result.Kind,
                name = result.Name,
                @namespace = result.Namespace,
                output = result.OutputDirectory,
                dryRun = result.DryRun,
                files = result.Files.Select(file => file.RelativePath),
            }, _json));

            return;
        }

        foreach(var file in result.Files) {
            output.WriteLine($"{(result.DryRun ? "plan" : "write")}: {Path.Combine(result.OutputDirectory, file.RelativePath)}");
        }

        output.WriteLine(result.DryRun
            ? "dry-run: no files were written."
            : $"created {result.Files.Count} file(s) in {result.OutputDirectory}.");
    }

    private static IEnumerable<ScaffoldFile> BuildFiles(string kind, string name, string ns) {
        const string header = "//\n// Copyright (c) Jeninnet.\n// Licensed under the MIT License.\n//\n\n";

        return kind switch {
            "command" => [
                new($"{name}Command.cs", header + $"using Jeninnet.CQRS.Interfaces;\n\nnamespace {ns};\n\npublic sealed record {name}Command(string Value) : ICommand<string>;\n"),
                new($"{name}CommandHandler.cs", header + $"using Jeninnet.CQRS.Interfaces;\n\nnamespace {ns};\n\npublic sealed class {name}CommandHandler : ICommandHandler<{name}Command, string> {{\n    public Task<string> HandleAsync({name}Command command, CancellationToken cancellationToken) => Task.FromResult(command.Value);\n}}\n"),
                new($"{name}CommandTests.cs", header + $"using Jeninnet.Assertions;\nusing Jeninnet.Assertions.MSTest;\nusing Microsoft.VisualStudio.TestTools.UnitTesting;\n\nnamespace {ns};\n\n[TestClass]\npublic sealed class {name}CommandTests {{\n    [TestMethod]\n    public async Task HandleAsync_ReturnsValue() {{\n        var result = await new {name}CommandHandler().HandleAsync(new {name}Command(\"value\"), default);\n        MSTestAssertions.That(() => result.Should().Be(\"value\"));\n    }}\n}}\n"),
            ],
            "query" => [
                new($"{name}Query.cs", header + $"using Jeninnet.CQRS.Interfaces;\n\nnamespace {ns};\n\npublic sealed record {name}Query(string Value) : IQuery<string>;\n"),
                new($"{name}QueryHandler.cs", header + $"using Jeninnet.CQRS.Interfaces;\n\nnamespace {ns};\n\npublic sealed class {name}QueryHandler : IQueryHandler<{name}Query, string> {{\n    public Task<string> HandleAsync({name}Query query, CancellationToken cancellationToken) => Task.FromResult(query.Value);\n}}\n"),
                new($"{name}QueryTests.cs", header + $"using Jeninnet.Assertions;\nusing Jeninnet.Assertions.MSTest;\nusing Microsoft.VisualStudio.TestTools.UnitTesting;\n\nnamespace {ns};\n\n[TestClass]\npublic sealed class {name}QueryTests {{\n    [TestMethod]\n    public async Task HandleAsync_ReturnsValue() {{\n        var result = await new {name}QueryHandler().HandleAsync(new {name}Query(\"value\"), default);\n        MSTestAssertions.That(() => result.Should().Be(\"value\"));\n    }}\n}}\n"),
            ],
            "endpoint" => [
                new($"{name}Endpoint.cs", header + $"using Jeninnet.CQRS.AspNetCore;\nusing Jeninnet.CQRS.Interfaces;\n\nnamespace {ns};\n\npublic sealed record {name}Request(string Value) : ICommand<string>;\n\n[CqrsEndpoint(\n    typeof({name}Request),\n    \"POST\",\n    \"/api/{Kebab(name)}\",\n    Name = \"{name}\",\n    Tag = \"{name}\")]\npublic static partial class {name}Endpoint {{\n}}\n"),
            ],
            "saga" => [
                new($"{name}SagaState.cs", header + $"using Jeninnet.CQRS.Sagas;\n\nnamespace {ns};\n\npublic sealed class {name}SagaState : ISagaState {{\n    public string CurrentState {{ get; set; }} = string.Empty;\n}}\n"),
                new($"{name}Saga.cs", header + $"using Jeninnet.CQRS.Interfaces;\nusing Jeninnet.CQRS.Sagas;\n\nnamespace {ns};\n\npublic enum {name}Event {{ Started = 0 }}\n\npublic sealed record {name}Started(string Id) : INotification;\n\npublic sealed class {name}Saga : SagaStateMachine<{name}SagaState, {name}Event> {{\n    protected override void Configure() {{\n        Initially(\"Completed\");\n        Correlate<{name}Started>({name}Event.Started, static message => message.Id)\n            .Initially()\n            .TransitionTo(\"Completed\")\n            .Completed();\n    }}\n}}\n"),
            ],
            "transport-test" => [
                new($"{name}TransportContractTests.cs", header + "using Microsoft.VisualStudio.TestTools.UnitTesting;\n\nnamespace " + ns + ";\n\n[TestClass]\npublic sealed class " + name + "TransportContractTests {\n    [TestMethod]\n    public void TransportFixture_IsReady() {\n        // Add the shared transport contract assertions from the transport package.\n    }\n}\n"),
            ],
            _ => [],
        };
    }

    private static string? Value(CliOptions options, string name) =>
        options.Values.TryGetValue(name, out var value) ? value : null;

    private static string Kebab(string value) {
        var builder = new System.Text.StringBuilder(value.Length + 8);
        for(var index = 0; index < value.Length; index++) {
            var character = value[index];
            if(char.IsUpper(character) && index > 0) {
                builder.Append('-');
            }

            builder.Append(char.ToLowerInvariant(character));
        }

        return builder.ToString();
    }

    private sealed record ScaffoldFile(string RelativePath, string Content);

    private sealed record ScaffoldResult(
        string Kind,
        string Name,
        string Namespace,
        string OutputDirectory,
        bool DryRun,
        IReadOnlyList<ScaffoldFile> Files);
}
