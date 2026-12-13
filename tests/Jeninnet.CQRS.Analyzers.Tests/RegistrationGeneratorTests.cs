//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//
namespace Jeninnet.CQRS.Analyzers.Tests;

[TestClass]
public sealed class RegistrationGeneratorTests {
    [TestMethod]
    public void Nullable_Reference_Results_Emit_Compiling_Registrations() {
        const string source =
            """
            #nullable enable
            using System;
            using System.Threading;
            using System.Threading.Tasks;
            using Jeninnet.CQRS;
            using Jeninnet.CQRS.Interfaces;

            namespace Contoso;

            public sealed record SellerDto(string Name);

            public sealed record GetSellerQuery(Guid Id) : IQuery<SellerDto?>;

            public sealed class GetSellerHandler : IQueryHandler<GetSellerQuery, SellerDto?> {
                public Task<SellerDto?> HandleAsync(GetSellerQuery query, CancellationToken cancellationToken) =>
                    Task.FromResult<SellerDto?>(null);
            }

            public sealed record CreateSellerCommand(string Name) : ICommand<SellerDto?>;

            public sealed class CreateSellerHandler : ICommandHandler<CreateSellerCommand, SellerDto?> {
                public Task<SellerDto?> HandleAsync(CreateSellerCommand command, CancellationToken cancellationToken) =>
                    Task.FromResult<SellerDto?>(null);
            }
            """;

        var run = GeneratorTestHost.Run(source);
        var errors = run.Output.GetDiagnostics()
                            .Where(static diagnostic => diagnostic.Severity == DiagnosticSeverity.Error)
                            .ToList();
        var generated = string.Join(
            Environment.NewLine,
            run.Result.Results.SelectMany(static result => result.GeneratedSources)
                              .Select(static generatedSource => generatedSource.SourceText.ToString()));

        MSTestAssertions.That(() => errors.Should().BeEmpty(
            string.Join(Environment.NewLine, errors.Select(static error => error.ToString()))));
        MSTestAssertions.That(() => generated.Should().Contain("SellerDto?"));
        MSTestAssertions.That(() => generated.Should().Contain("GetSellerQuery"));
        MSTestAssertions.That(() => generated.Should().Contain("CreateSellerCommand"));
    }
}
