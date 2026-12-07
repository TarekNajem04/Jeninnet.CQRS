//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//
namespace Jeninnet.CQRS.Analyzers.Tests;

[TestClass]
public sealed class MigrationCodeFixTests {
    private const string HEADER =
        """
        #nullable enable
        using System;
        using System.Threading;
        using System.Threading.Tasks;

        """;

    private const string MEDIATR_STUBS =
        """
        namespace MediatR {
            public interface IRequest<TResponse> { }
            public interface IRequestHandler<TRequest, TResponse> {
                Task<TResponse> Handle(TRequest request, CancellationToken cancellationToken);
            }
            public interface INotification { }
            public interface INotificationHandler<TNotification> where TNotification : INotification {
                Task Handle(TNotification notification, CancellationToken cancellationToken);
            }
        }

        """;

    private const string NSERVICEBUS_STUBS =
        """
        namespace NServiceBus {
            public interface IHandleMessages<TMessage> { }
        }

        """;

    [TestMethod]
    public async Task RequestAndHandler_CodeFixProducesCompilingCommandFlowAsync() {
        const string source =
            """
            public sealed record CreateOrder(string Id) : MediatR.IRequest<string>;

            public sealed class CreateOrderHandler : MediatR.IRequestHandler<CreateOrder, string> {
                public Task<string> Handle(CreateOrder request, CancellationToken cancellationToken) =>
                    Task.FromResult(request.Id);
            }
            """;

        var document = await ApplyCommandFixesAsync(
            HEADER + MEDIATR_STUBS + source,
            maxFixes: 2).ConfigureAwait(false);

        var compilation = await AnalyzerTestHost.GetCompilationAsync(document).ConfigureAwait(false);
        AnalyzerTestHost.EnsureCompiles(compilation);

        var text = (await document.GetTextAsync().ConfigureAwait(false)).ToString();
        MSTestAssertions.That(() => text.Should().Contain("Jeninnet.CQRS.Interfaces.ICommand<string>"));
        MSTestAssertions.That(() => text.Should().Contain("Jeninnet.CQRS.Interfaces.ICommandHandler<CreateOrder, string>"));
        MSTestAssertions.That(() => text.Should().Contain("HandleAsync"));
        MSTestAssertions.That(() => text.Should().NotContain("MediatR.IRequest"));
    }

    [TestMethod]
    public async Task NotificationHandler_CodeFixProducesCompilingNotificationFlowAsync() {
        const string source =
            """
            public sealed record OrderPlaced(string Id) : MediatR.INotification;

            public sealed class OrderPlacedHandler : MediatR.INotificationHandler<OrderPlaced> {
                public Task Handle(OrderPlaced notification, CancellationToken cancellationToken) =>
                    Task.CompletedTask;
            }
            """;

        var document = await ApplyFixesAsync(
            HEADER + MEDIATR_STUBS + source,
            static diagnostic => diagnostic.Properties["MediatRType"] is "INotificationHandler"
                ? "INotificationHandler"
                : "INotification",
            maxFixes: 2).ConfigureAwait(false);

        var compilation = await AnalyzerTestHost.GetCompilationAsync(document).ConfigureAwait(false);
        AnalyzerTestHost.EnsureCompiles(compilation);

        var text = (await document.GetTextAsync().ConfigureAwait(false)).ToString();
        MSTestAssertions.That(() => text.Should().Contain("Jeninnet.CQRS.Interfaces.INotification"));
        MSTestAssertions.That(() => text.Should().Contain("Jeninnet.CQRS.Interfaces.INotificationHandler<OrderPlaced>"));
        MSTestAssertions.That(() => text.Should().Contain("HandleAsync"));
    }

    [TestMethod]
    public async Task SecondTierMigrationDiagnostics_AreReviewOnlyAsync() {
        const string source =
            """
            public sealed class OrderPlacedHandler : NServiceBus.IHandleMessages<string> { }
            """;

        using var workspace = new AdhocWorkspace();
        var document = AnalyzerTestHost.CreateDocument(workspace, HEADER + NSERVICEBUS_STUBS + source);
        var diagnostics = await AnalyzerTestHost.GetMigrationDiagnosticsAsync(document).ConfigureAwait(false);
        var diagnostic = diagnostics.Single(static candidate => candidate.Id == "CQRS0014");

        var actions = await GetActionsAsync(document, diagnostic).ConfigureAwait(false);

        MSTestAssertions.That(() => actions.Should().BeEmpty());
    }

    private static Task<Document> ApplyCommandFixesAsync(string source, int maxFixes) =>
        ApplyFixesAsync(source, static _ => "ICommand", maxFixes);

    private static async Task<Document> ApplyFixesAsync(
        string source,
        Func<Diagnostic, string> titleFragment,
        int maxFixes) {
        using var workspace = new AdhocWorkspace();
        var document = AnalyzerTestHost.CreateDocument(workspace, source);

        for(var index = 0; index < maxFixes; index++) {
            var diagnostics = await AnalyzerTestHost.GetMigrationDiagnosticsAsync(document).ConfigureAwait(false);
            var diagnostic = diagnostics.FirstOrDefault(static candidate => candidate.Id == "CQRS0010");

            if(diagnostic is null) {
                break;
            }

            var actions = await GetActionsAsync(document, diagnostic).ConfigureAwait(false);
            var action = actions.First(candidate =>
                candidate.Title.Contains(titleFragment(diagnostic), StringComparison.Ordinal));
            var operations = await action.GetOperationsAsync(CancellationToken.None).ConfigureAwait(false);
            var applied = operations.OfType<ApplyChangesOperation>().Single();
            document = applied.ChangedSolution.GetDocument(document.Id)
                ?? throw new InvalidOperationException("The code fix removed the document.");
        }

        var remaining = await AnalyzerTestHost.GetMigrationDiagnosticsAsync(document).ConfigureAwait(false);
        MSTestAssertions.That(() => remaining.Should().BeEmpty());

        return document;
    }

    private static async Task<IReadOnlyList<CodeAction>> GetActionsAsync(Document document, Diagnostic diagnostic) {
        var actions = new List<CodeAction>();
        var provider = new MediatRMigrationCodeFixProvider();
        var context = new CodeFixContext(
            document,
            diagnostic,
            (action, _) => actions.Add(action),
            CancellationToken.None);

        await provider.RegisterCodeFixesAsync(context).ConfigureAwait(false);

        return actions;
    }
}
