//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//
namespace Jeninnet.CQRS.Analyzers.Tests;

/// <summary>
/// Runs the CQRS registration source generator over an in-memory compilation.
/// </summary>
internal static class GeneratorTestHost {
    internal static GeneratorRun Run(string source) {
        var references = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!)
            .Split(Path.PathSeparator)
            .Select(static path => (MetadataReference)MetadataReference.CreateFromFile(path))
            .ToList();

        references.Add(MetadataReference.CreateFromFile(typeof(Jeninnet.CQRS.Interfaces.ICommand<>).Assembly.Location));
        references.Add(MetadataReference.CreateFromFile(typeof(Jeninnet.CQRS.Interfaces.ICqrsBroker).Assembly.Location));
        references.Add(MetadataReference.CreateFromFile(typeof(Jeninnet.CQRS.Unit).Assembly.Location));
        references.Add(MetadataReference.CreateFromFile(typeof(Microsoft.Extensions.DependencyInjection.IServiceCollection).Assembly.Location));
        references.Add(MetadataReference.CreateFromFile(typeof(Microsoft.Extensions.DependencyInjection.ServiceDescriptor).Assembly.Location));
        references.Add(MetadataReference.CreateFromFile(typeof(Microsoft.Extensions.Configuration.IConfiguration).Assembly.Location));

        var compilation = CSharpCompilation.Create(
            "GeneratorTest",
            [
                CSharpSyntaxTree.ParseText(
                    "global using System;\nglobal using System.Threading;\nglobal using System.Threading.Tasks;",
                    new CSharpParseOptions(LanguageVersion.Latest)),
                CSharpSyntaxTree.ParseText(source, new CSharpParseOptions(LanguageVersion.Latest))
            ],
            references,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable));

        var driver = CSharpGeneratorDriver.Create(new Jeninnet.CQRS.Generators.CqrsRegistrationGenerator());
        var result = driver.RunGeneratorsAndUpdateCompilation(compilation, out var output, out var diagnostics);

        return new GeneratorRun(result.GetRunResult(), output, diagnostics);
    }
}

internal sealed record GeneratorRun(
    GeneratorDriverRunResult Result,
    Compilation Output,
    ImmutableArray<Diagnostic> Diagnostics);
