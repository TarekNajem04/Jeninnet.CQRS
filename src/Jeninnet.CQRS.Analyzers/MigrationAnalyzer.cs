//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//
namespace Jeninnet.CQRS.Analyzers;

/// <summary>
/// Detects MediatR and MassTransit concepts and points to the migration guide. MediatR contract
/// diagnostics have code fixes; MassTransit consumers, sagas, and outbox diagnostics are
/// review-only because their transport and transaction semantics differ.
/// </summary>
/// <remarks>
/// Detection is namespace- and symbol-based. The analyzer does not reference either package, so
/// projects that do not use them pay no runtime or assembly-load cost.
/// </remarks>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class MigrationAnalyzer : DiagnosticAnalyzer {
    private const string MEDIATR_NAMESPACE = "MediatR";
    private const string MASSTRANSIT_NAMESPACE = "MassTransit";

    /// <inheritdoc />
    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics =>
        ImmutableArray.Create(
            DiagnosticDescriptors.MediatRContract,
            DiagnosticDescriptors.MassTransitConsumer,
            DiagnosticDescriptors.MassTransitSaga,
            DiagnosticDescriptors.MassTransitOutbox);

    /// <inheritdoc />
    public override void Initialize(AnalysisContext context) {
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.EnableConcurrentExecution();

        context.RegisterSymbolAction(AnalyzeNamedType, SymbolKind.NamedType);
        context.RegisterOperationAction(AnalyzeInvocation, OperationKind.Invocation);
    }

    private static void AnalyzeNamedType(SymbolAnalysisContext context) {
        if(context.Symbol is not INamedTypeSymbol type ||
           type.IsImplicitlyDeclared ||
           type.TypeKind is not (TypeKind.Class or TypeKind.Struct) ||
           type.TypeParameters.Length > 0) {
            return;
        }

        AnalyzeMediatR(context, type);
        AnalyzeMassTransitConsumer(context, type);
        AnalyzeMassTransitSaga(context, type);
    }

    private static void AnalyzeMediatR(SymbolAnalysisContext context, INamedTypeSymbol type) {
        MediatRMapping? selected = null;

        foreach(var contract in type.AllInterfaces) {
            var mapping = MapMediatR(contract);

            if(mapping is not null && (selected is null || mapping.Priority < selected.Priority)) {
                selected = mapping;
            }
        }

        if(selected is null) {
            return;
        }

        var properties = ImmutableDictionary<string, string?>.Empty
            .Add("Kind", selected.Kind)
            .Add("MediatRType", selected.MediatRType)
            .Add("JeninnetType", selected.JeninnetType)
            .Add("Arity", selected.Arity.ToString());

        context.ReportDiagnostic(Diagnostic.Create(
            DiagnosticDescriptors.MediatRContract,
            AnalyzerLocations.Identifier(type),
            properties,
            type.Name,
            selected.MediatRType,
            selected.JeninnetType));
    }

    private static void AnalyzeMassTransitConsumer(SymbolAnalysisContext context, INamedTypeSymbol type) {
        foreach(var contract in type.AllInterfaces) {
            if(contract.Name != "IConsumer" ||
               contract.Arity != 1 ||
               !IsInNamespace(contract.ContainingNamespace, MASSTRANSIT_NAMESPACE)) {
                continue;
            }

            context.ReportDiagnostic(Diagnostic.Create(
                DiagnosticDescriptors.MassTransitConsumer,
                AnalyzerLocations.Identifier(type),
                type.Name,
                contract.ToDisplayString()));

            return;
        }
    }

    private static void AnalyzeMassTransitSaga(SymbolAnalysisContext context, INamedTypeSymbol type) {
        for(var baseType = type.BaseType; baseType is not null; baseType = baseType.BaseType) {
            if(baseType.Name == "MassTransitStateMachine" &&
               baseType.Arity == 1 &&
               IsInNamespace(baseType.ContainingNamespace, MASSTRANSIT_NAMESPACE)) {
                context.ReportDiagnostic(Diagnostic.Create(
                    DiagnosticDescriptors.MassTransitSaga,
                    AnalyzerLocations.Identifier(type),
                    type.Name,
                    baseType.ToDisplayString()));

                return;
            }
        }
    }

    private static void AnalyzeInvocation(OperationAnalysisContext context) {
        if(context.Operation is not IInvocationOperation invocation) {
            return;
        }

        var method = invocation.TargetMethod;

        if(!method.Name.Contains("Outbox", StringComparison.Ordinal) ||
           !IsMassTransitSymbol(method)) {
            return;
        }

        context.ReportDiagnostic(Diagnostic.Create(
            DiagnosticDescriptors.MassTransitOutbox,
            invocation.Syntax.GetLocation(),
            method.Name));
    }

    private static MediatRMapping? MapMediatR(INamedTypeSymbol contract) {
        if(!IsInNamespace(contract.ContainingNamespace, MEDIATR_NAMESPACE)) {
            return null;
        }

        return (contract.Name, contract.Arity) switch {
            ("IRequestHandler", 2) => new MediatRMapping(
                "RequestHandler",
                "IRequestHandler",
                "ICommandHandler<TRequest,TResponse> or IQueryHandler<TRequest,TResponse>",
                arity: 2,
                priority: 0),
            ("IRequestHandler", 1) => new MediatRMapping(
                "RequestHandler",
                "IRequestHandler",
                "ICommandHandler<TRequest>",
                arity: 1,
                priority: 0),
            ("INotificationHandler", 1) => new MediatRMapping(
                "NotificationHandler",
                "INotificationHandler",
                "INotificationHandler<TNotification>",
                arity: 1,
                priority: 1),
            ("IPipelineBehavior", 2) => new MediatRMapping(
                "PipelineBehavior",
                "IPipelineBehavior",
                "IPipelineBehavior<TRequest,TResponse>",
                arity: 2,
                priority: 2),
            ("IStreamRequestHandler", 2) => new MediatRMapping(
                "StreamRequestHandler",
                "IStreamRequestHandler",
                "IStreamQueryHandler<TQuery,TItem>",
                arity: 2,
                priority: 3),
            ("IRequest", 1) => new MediatRMapping(
                "Request",
                "IRequest",
                "ICommand<TResponse> or IQuery<TResponse>",
                arity: 1,
                priority: 4),
            ("IRequest", 0) => new MediatRMapping(
                "Request",
                "IRequest",
                "ICommand",
                arity: 0,
                priority: 4),
            ("INotification", 0) => new MediatRMapping(
                "Notification",
                "INotification",
                "INotification",
                arity: 0,
                priority: 5),
            ("IStreamRequest", 1) => new MediatRMapping(
                "StreamRequest",
                "IStreamRequest",
                "IStreamQuery<TItem>",
                arity: 1,
                priority: 6),
            ("IRequestExceptionHandler", 3) => new MediatRMapping(
                "ExceptionHandler",
                "IRequestExceptionHandler",
                "ICqrsExceptionHandler<TRequest,TResponse>",
                arity: 3,
                priority: 7),
            ("IRequestExceptionAction", 2) => new MediatRMapping(
                "ExceptionAction",
                "IRequestExceptionAction",
                "ICqrsExceptionAction<TRequest>",
                arity: 2,
                priority: 8),
            _ => null,
        };
    }

    private static bool IsMassTransitSymbol(IMethodSymbol method) {
        if(IsInNamespace(method.ContainingNamespace, MASSTRANSIT_NAMESPACE)) {
            return true;
        }

        var assembly = method.ContainingAssembly.Name;

        return string.Equals(assembly, MASSTRANSIT_NAMESPACE, StringComparison.Ordinal) ||
            assembly.StartsWith(MASSTRANSIT_NAMESPACE + ".", StringComparison.Ordinal);
    }

    private static bool IsInNamespace(INamespaceSymbol? namespaceSymbol, string expected) {
        var name = namespaceSymbol?.ToDisplayString();

        return name is not null &&
            (string.Equals(name, expected, StringComparison.Ordinal) ||
             name.StartsWith(expected + ".", StringComparison.Ordinal));
    }

    private sealed class MediatRMapping {
        public MediatRMapping(string kind, string mediatRType, string jeninnetType, int arity, int priority) {
            Kind = kind;
            MediatRType = mediatRType;
            JeninnetType = jeninnetType;
            Arity = arity;
            Priority = priority;
        }

        public string Kind { get; }
        public string MediatRType { get; }
        public string JeninnetType { get; }
        public int Arity { get; }
        public int Priority { get; }
    }
}
