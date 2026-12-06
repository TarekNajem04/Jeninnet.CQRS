//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//
namespace Jeninnet.CQRS.Analyzers.Tests;

/// <summary>
/// Builds in-memory compilations and runs the analyzer/code-fix providers over them.
/// Sources that do not compile are rejected loudly: analyzer results on broken code
/// would be meaningless.
/// </summary>
internal static class AnalyzerTestHost {
    internal static async Task<IReadOnlyList<Diagnostic>> GetAnalyzerDiagnosticsAsync(string source) {
        using var workspace = new AdhocWorkspace();
        var document = CreateDocument(workspace, source);
        var compilation = await GetCompilationAsync(document).ConfigureAwait(false);
        EnsureCompiles(compilation);

        var analyzers = ImmutableArray.Create<DiagnosticAnalyzer>(
            new CqrsMisuseAnalyzer(),
            new MigrationAnalyzer());

        var diagnostics = await compilation.WithAnalyzers(analyzers)
                                           .GetAnalyzerDiagnosticsAsync()
                                           .ConfigureAwait(false);

        return diagnostics.Where(static diagnostic => diagnostic.Id.StartsWith("CQRS", StringComparison.Ordinal)).ToList();
    }

    internal static async Task<IReadOnlyList<Diagnostic>> GetMigrationDiagnosticsAsync(Document document) {
        var compilation = await GetCompilationAsync(document).ConfigureAwait(false);
        var diagnostics = await compilation
            .WithAnalyzers(ImmutableArray.Create<DiagnosticAnalyzer>(new MigrationAnalyzer()))
            .GetAnalyzerDiagnosticsAsync()
            .ConfigureAwait(false);

        return diagnostics.Where(static diagnostic => diagnostic.Id.StartsWith("CQRS", StringComparison.Ordinal)).ToList();
    }

    internal static Document CreateDocument(AdhocWorkspace workspace, string source) {
        var references = AppDomain.CurrentDomain.GetAssemblies()
                                                .Where(static assembly => !assembly.IsDynamic && !string.IsNullOrEmpty(assembly.Location))
                                                .Select(static assembly => (MetadataReference)MetadataReference.CreateFromFile(assembly.Location))
                                                .ToList();

        // The message contracts and the handler contracts live in separate assemblies after CQRS-65.
        references.Add(MetadataReference.CreateFromFile(typeof(Jeninnet.CQRS.Interfaces.ICommand<>).Assembly.Location));
        references.Add(MetadataReference.CreateFromFile(typeof(Jeninnet.CQRS.Interfaces.ICommandHandler<,>).Assembly.Location));

        var project = workspace.AddProject("TestProject", LanguageNames.CSharp)
                               .WithParseOptions(new CSharpParseOptions(LanguageVersion.Latest))
                               .WithCompilationOptions(new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary))
                               .AddMetadataReferences(references);

        return project.AddDocument("Test.cs", SourceText.From(source));
    }

    internal static async Task<Compilation> GetCompilationAsync(Document document) =>
        await document.Project.GetCompilationAsync().ConfigureAwait(false)
        ?? throw new InvalidOperationException("No compilation was produced.");

    internal static void EnsureCompiles(Compilation compilation) {
        var errors = compilation.GetDiagnostics()
                                .Where(static diagnostic => diagnostic.Severity == DiagnosticSeverity.Error)
                                .ToList();

        if(errors.Count > 0) {
            throw new InvalidOperationException("Test source has errors: " + string.Join("; ", errors.Select(static error => error.GetMessage())));
        }
    }
}
