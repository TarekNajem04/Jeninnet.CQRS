//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//
namespace Jeninnet.CQRS.Analyzers;

/// <summary>
/// Suggests Jeninnet.CQRS contracts for MediatR requests, handlers, notifications, pipeline
/// behaviors, and stream requests. The command-vs-query choice is offered explicitly; MassTransit
/// diagnostics stay review-only because they change transport and transaction structure.
/// </summary>
[ExportCodeFixProvider(LanguageNames.CSharp, Name = nameof(MediatRMigrationCodeFixProvider))]
[Shared]
public sealed class MediatRMigrationCodeFixProvider : CodeFixProvider {
    private const string TARGET_NAMESPACE = "Jeninnet.CQRS.Interfaces";

    /// <inheritdoc />
    public override ImmutableArray<string> FixableDiagnosticIds =>
        ImmutableArray.Create(DiagnosticDescriptors.MEDIATR_CONTRACT_ID);

    /// <inheritdoc />
    public override FixAllProvider? GetFixAllProvider() => null;

    /// <inheritdoc />
    public override async Task RegisterCodeFixesAsync(CodeFixContext context) {
        var root = await context.Document.GetSyntaxRootAsync(context.CancellationToken).ConfigureAwait(false);

        if(root is null) {
            return;
        }

        foreach(var diagnostic in context.Diagnostics) {
            if(!TryGetMediatRTarget(diagnostic, out var mediatRType, out var arity)) {
                continue;
            }

            var declaration = root.FindNode(diagnostic.Location.SourceSpan, getInnermostNodeForTie: true)
                                  .FirstAncestorOrSelf<TypeDeclarationSyntax>();

            if(declaration is null) {
                continue;
            }

            var baseType = FindBaseType(declaration, mediatRType);

            if(baseType is null) {
                continue;
            }

            var handleMethods = declaration.Members
                .OfType<MethodDeclarationSyntax>()
                .Where(static method => method.Identifier.ValueText == "Handle")
                .ToArray();

            foreach(var target in GetTargets(mediatRType, arity)) {
                if(ShouldSkipTarget(target, handleMethods)) {
                    continue;
                }

                context.RegisterCodeFix(
                    CodeAction.Create(
                        $"Use {target.DisplayName}",
                        cancellationToken => ApplyAsync(
                            context.Document,
                            declaration,
                            baseType,
                            target,
                            cancellationToken),
                        equivalenceKey: $"{target.TypeName}:{target.RenameHandler}"),
                    diagnostic);
            }
        }
    }

    private static async Task<Document> ApplyAsync(
        Document document,
        TypeDeclarationSyntax declaration,
        BaseTypeSyntax baseType,
        CodeFixTarget target,
        CancellationToken cancellationToken) {
        var root = await document.GetSyntaxRootAsync(cancellationToken).ConfigureAwait(false);

        if(root is null) {
            return document;
        }

        var typeArguments = GetTypeArguments(baseType.Type);
        var replacement = SyntaxFactory
            .ParseTypeName($"global::{TARGET_NAMESPACE}.{target.TypeName}{typeArguments}")
            .WithTriviaFrom(baseType.Type);
        var updatedDeclaration = declaration.ReplaceNode(baseType, baseType.WithType(replacement));

        if(target.RenameHandler) {
            var methods = updatedDeclaration.Members
                .OfType<MethodDeclarationSyntax>()
                .Where(static method => method.Identifier.ValueText == "Handle")
                .ToArray();

            if(methods.Any(static method => method.ExplicitInterfaceSpecifier is not null)) {
                return document;
            }

            updatedDeclaration = updatedDeclaration.ReplaceNodes(
                methods,
                static (original, _) => original.WithIdentifier(
                    SyntaxFactory.Identifier("HandleAsync")
                        .WithTriviaFrom(original.Identifier)));
        }

        return document.WithSyntaxRoot(root.ReplaceNode(declaration, updatedDeclaration));
    }

    private static IReadOnlyList<CodeFixTarget> GetTargets(string mediatRType, int arity) =>
        (mediatRType, arity) switch {
            ("IRequest", 1) =>
            [
                new CodeFixTarget("ICommand", "ICommand<TResponse>", renameHandler: false),
                new CodeFixTarget("IQuery", "IQuery<TResponse>", renameHandler: false),
            ],
            ("IRequest", 0) =>
            [
                new CodeFixTarget("ICommand", "ICommand", renameHandler: false),
            ],
            ("IRequestHandler", 2) =>
            [
                new CodeFixTarget("ICommandHandler", "ICommandHandler<TRequest,TResponse>", renameHandler: true),
                new CodeFixTarget("IQueryHandler", "IQueryHandler<TRequest,TResponse>", renameHandler: true),
            ],
            ("IRequestHandler", 1) =>
            [
                new CodeFixTarget("ICommandHandler", "ICommandHandler<TRequest>", renameHandler: true),
            ],
            ("INotification", 0) =>
            [
                new CodeFixTarget("INotification", "INotification", renameHandler: false),
            ],
            ("INotificationHandler", 1) =>
            [
                new CodeFixTarget("INotificationHandler", "INotificationHandler<TNotification>", renameHandler: true),
            ],
            ("IStreamRequest", 1) =>
            [
                new CodeFixTarget("IStreamQuery", "IStreamQuery<TItem>", renameHandler: false),
            ],
            ("IStreamRequestHandler", 2) =>
            [
                new CodeFixTarget("IStreamQueryHandler", "IStreamQueryHandler<TQuery,TItem>", renameHandler: true),
            ],
            _ => [],
        };

    private static bool TryGetMediatRTarget(Diagnostic diagnostic, out string mediatRType, out int arity) {
        mediatRType = string.Empty;
        arity = 0;

        if(!diagnostic.Properties.TryGetValue("MediatRType", out var type) || string.IsNullOrEmpty(type)) {
            return false;
        }

        if(!diagnostic.Properties.TryGetValue("Arity", out var arityText) || !int.TryParse(arityText, out arity)) {
            return false;
        }

        mediatRType = type!;

        return true;
    }

    private static bool ShouldSkipTarget(CodeFixTarget target, MethodDeclarationSyntax[] handleMethods) =>
        target.RenameHandler &&
        (handleMethods.Length is 0 ||
         handleMethods.Any(static method => method.ExplicitInterfaceSpecifier is not null));

    private static BaseTypeSyntax? FindBaseType(TypeDeclarationSyntax declaration, string mediatRType) {
        if(declaration.BaseList is null) {
            return null;
        }

        return declaration.BaseList.Types.FirstOrDefault(baseType =>
            string.Equals(GetSimpleName(baseType.Type)?.Identifier.ValueText, mediatRType, StringComparison.Ordinal));
    }

    private static SimpleNameSyntax? GetSimpleName(TypeSyntax type) =>
        type switch {
            SimpleNameSyntax simple => simple,
            QualifiedNameSyntax qualified => GetSimpleName(qualified.Right),
            AliasQualifiedNameSyntax alias => GetSimpleName(alias.Name),
            _ => null,
        };

    private static string GetTypeArguments(TypeSyntax type) =>
        GetSimpleName(type) is GenericNameSyntax generic
            ? generic.TypeArgumentList.ToString()
            : string.Empty;

    private sealed class CodeFixTarget {
        public CodeFixTarget(string typeName, string displayName, bool renameHandler) {
            TypeName = typeName;
            DisplayName = displayName;
            RenameHandler = renameHandler;
        }

        public string TypeName { get; }
        public string DisplayName { get; }
        public bool RenameHandler { get; }
    }
}
