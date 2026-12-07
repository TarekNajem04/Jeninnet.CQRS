//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//
namespace Jeninnet.CQRS.Analyzers;

/// <summary>
/// Detects MediatR, MassTransit, NServiceBus, Rebus, and CAP concepts and points to the migration
/// guides. MediatR contract diagnostics have code fixes; peer transport, saga, startup, and outbox
/// diagnostics are review-only because their transport, lifetime, and transaction semantics differ.
/// </summary>
/// <remarks>
/// Detection is namespace-, symbol-, and signature-based. The analyzer does not reference any peer
/// package, so projects that do not use them pay no runtime or assembly-load cost.
/// </remarks>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class MigrationAnalyzer : DiagnosticAnalyzer {
    private const string MEDIATR_NAMESPACE = "MediatR";
    private const string MASSTRANSIT_NAMESPACE = "MassTransit";
    private const string NSERVICEBUS_NAMESPACE = "NServiceBus";
    private const string REBUS_NAMESPACE = "Rebus";
    private const string CAP_NAMESPACE = "DotNetCore.CAP";

    /// <inheritdoc />
    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics =>
        ImmutableArray.Create(
            DiagnosticDescriptors.MediatRContract,
            DiagnosticDescriptors.MassTransitConsumer,
            DiagnosticDescriptors.MassTransitSaga,
            DiagnosticDescriptors.MassTransitOutbox,
            DiagnosticDescriptors.NServiceBusHandler,
            DiagnosticDescriptors.NServiceBusSaga,
            DiagnosticDescriptors.NServiceBusStartup,
            DiagnosticDescriptors.NServiceBusOutbox,
            DiagnosticDescriptors.RebusHandler,
            DiagnosticDescriptors.RebusSaga,
            DiagnosticDescriptors.RebusOutbox,
            DiagnosticDescriptors.CapSubscriber,
            DiagnosticDescriptors.CapRegistration);

    /// <inheritdoc />
    public override void Initialize(AnalysisContext context) {
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.EnableConcurrentExecution();

        context.RegisterSymbolAction(AnalyzeNamedType, SymbolKind.NamedType);
        context.RegisterSymbolAction(AnalyzeMethod, SymbolKind.Method);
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
        AnalyzeNServiceBus(context, type);
        AnalyzeRebus(context, type);
        AnalyzeCap(context, type);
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

    private static void AnalyzeNServiceBus(SymbolAnalysisContext context, INamedTypeSymbol type) {
        var isSaga = AnalyzeNServiceBusSaga(context, type);

        AnalyzeNServiceBusStartup(context, type);

        if(!isSaga) {
            AnalyzeNServiceBusHandler(context, type);
        }
    }

    private static bool AnalyzeNServiceBusSaga(SymbolAnalysisContext context, INamedTypeSymbol type) {
        for(var baseType = type.BaseType; baseType is not null; baseType = baseType.BaseType) {
            if(baseType.Name == "Saga" &&
               baseType.Arity <= 1 &&
               IsInNamespace(baseType.ContainingNamespace, NSERVICEBUS_NAMESPACE)) {
                context.ReportDiagnostic(Diagnostic.Create(
                    DiagnosticDescriptors.NServiceBusSaga,
                    AnalyzerLocations.Identifier(type),
                    type.Name));

                return true;
            }
        }

        return false;
    }

    private static void AnalyzeNServiceBusHandler(SymbolAnalysisContext context, INamedTypeSymbol type) {
        foreach(var contract in type.AllInterfaces) {
            if(contract.Arity != 1 ||
               !IsInNamespace(contract.ContainingNamespace, NSERVICEBUS_NAMESPACE)) {
                continue;
            }

            if(contract.Name is not ("IHandleMessages" or "IHandleTimeouts" or "IAmStartedByMessages")) {
                continue;
            }

            context.ReportDiagnostic(Diagnostic.Create(
                DiagnosticDescriptors.NServiceBusHandler,
                AnalyzerLocations.Identifier(type),
                type.Name,
                contract.ToDisplayString()));

            return;
        }
    }

    private static void AnalyzeNServiceBusStartup(SymbolAnalysisContext context, INamedTypeSymbol type) {
        foreach(var contract in type.AllInterfaces) {
            if(contract.Arity != 0 ||
               !IsInNamespace(contract.ContainingNamespace, NSERVICEBUS_NAMESPACE)) {
                continue;
            }

            if(contract.Name is not ("IWantToRunWhenEndpointStartsAndStops" or "IAmAStartup")) {
                continue;
            }

            context.ReportDiagnostic(Diagnostic.Create(
                DiagnosticDescriptors.NServiceBusStartup,
                AnalyzerLocations.Identifier(type),
                type.Name,
                contract.Name));

            return;
        }
    }

    private static void AnalyzeRebus(SymbolAnalysisContext context, INamedTypeSymbol type) {
        var isSaga = AnalyzeRebusSaga(context, type);

        if(!isSaga) {
            AnalyzeRebusHandler(context, type);
        }
    }

    private static bool AnalyzeRebusSaga(SymbolAnalysisContext context, INamedTypeSymbol type) {
        for(var baseType = type.BaseType; baseType is not null; baseType = baseType.BaseType) {
            if(baseType.Name == "Saga" &&
               baseType.Arity <= 1 &&
               IsInNamespace(baseType.ContainingNamespace, REBUS_NAMESPACE)) {
                context.ReportDiagnostic(Diagnostic.Create(
                    DiagnosticDescriptors.RebusSaga,
                    AnalyzerLocations.Identifier(type),
                    type.Name));

                return true;
            }
        }

        foreach(var contract in type.AllInterfaces) {
            if(contract.Name == "IAmInitiatedBy" &&
               contract.Arity == 1 &&
               IsInNamespace(contract.ContainingNamespace, REBUS_NAMESPACE)) {
                context.ReportDiagnostic(Diagnostic.Create(
                    DiagnosticDescriptors.RebusSaga,
                    AnalyzerLocations.Identifier(type),
                    type.Name));

                return true;
            }
        }

        return false;
    }

    private static void AnalyzeRebusHandler(SymbolAnalysisContext context, INamedTypeSymbol type) {
        foreach(var contract in type.AllInterfaces) {
            if(contract.Name == "IHandleMessages" &&
               contract.Arity == 1 &&
               IsInNamespace(contract.ContainingNamespace, REBUS_NAMESPACE)) {
                context.ReportDiagnostic(Diagnostic.Create(
                    DiagnosticDescriptors.RebusHandler,
                    AnalyzerLocations.Identifier(type),
                    type.Name,
                    contract.ToDisplayString()));

                return;
            }
        }
    }

    private static void AnalyzeCap(SymbolAnalysisContext context, INamedTypeSymbol type) {
        if(!IsCapSubscriber(type)) {
            return;
        }

        context.ReportDiagnostic(Diagnostic.Create(
            DiagnosticDescriptors.CapSubscriber,
            AnalyzerLocations.Identifier(type),
            type.Name));
    }

    private static void AnalyzeMethod(SymbolAnalysisContext context) {
        if(context.Symbol is not IMethodSymbol method ||
           method.MethodKind != MethodKind.Ordinary ||
           method.IsImplicitlyDeclared ||
           method.ContainingType is null ||
           !HasAttribute(method, CAP_NAMESPACE, "CapSubscribeAttribute") ||
           IsCapSubscriber(method.ContainingType)) {
            return;
        }

        context.ReportDiagnostic(Diagnostic.Create(
            DiagnosticDescriptors.CapSubscriber,
            AnalyzerLocations.Identifier(method),
            method.Name));
    }

    private static bool IsCapSubscriber(INamedTypeSymbol type) =>
        type.AllInterfaces.Any(static contract =>
            contract.Name == "ICapSubscribe" &&
            contract.Arity == 0 &&
            IsInNamespace(contract.ContainingNamespace, CAP_NAMESPACE)) ||
        HasAttribute(type, CAP_NAMESPACE, "CapSubscribeAttribute");

    private static void AnalyzeInvocation(OperationAnalysisContext context) {
        if(context.Operation is not IInvocationOperation invocation) {
            return;
        }

        var method = invocation.TargetMethod;

        if(method.Name.Contains("Outbox", StringComparison.Ordinal) &&
           IsMassTransitSymbol(method)) {
            context.ReportDiagnostic(Diagnostic.Create(
                DiagnosticDescriptors.MassTransitOutbox,
                invocation.Syntax.GetLocation(),
                method.Name));

            return;
        }

        if(method.Name == "EnableOutbox" && IsPeerMethod(method, NSERVICEBUS_NAMESPACE)) {
            context.ReportDiagnostic(Diagnostic.Create(
                DiagnosticDescriptors.NServiceBusOutbox,
                invocation.Syntax.GetLocation(),
                method.Name));

            return;
        }

        if(method.Name == "AddSaga" && IsPeerMethod(method, NSERVICEBUS_NAMESPACE)) {
            context.ReportDiagnostic(Diagnostic.Create(
                DiagnosticDescriptors.NServiceBusSaga,
                invocation.Syntax.GetLocation(),
                method.Name));

            return;
        }

        if(method.Name == "Outbox" && IsPeerMethod(method, REBUS_NAMESPACE)) {
            context.ReportDiagnostic(Diagnostic.Create(
                DiagnosticDescriptors.RebusOutbox,
                invocation.Syntax.GetLocation(),
                method.Name));

            return;
        }

        if(method.Name == "Sagas" && IsPeerMethod(method, REBUS_NAMESPACE)) {
            context.ReportDiagnostic(Diagnostic.Create(
                DiagnosticDescriptors.RebusSaga,
                invocation.Syntax.GetLocation(),
                method.Name));

            return;
        }

        if(method.Name == "AddCap" && IsPeerMethod(method, CAP_NAMESPACE)) {
            context.ReportDiagnostic(Diagnostic.Create(
                DiagnosticDescriptors.CapRegistration,
                invocation.Syntax.GetLocation(),
                method.Name));
        }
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

        return IsPeerAssembly(method.ContainingAssembly, MASSTRANSIT_NAMESPACE);
    }

    private static bool IsPeerMethod(IMethodSymbol method, string expected) =>
        IsInNamespace(method.ContainingNamespace, expected) ||
        IsPeerAssembly(method.ContainingAssembly, expected) ||
        ContainsPeerType(method.ReturnType, expected) ||
        method.Parameters.Any(parameter => ContainsPeerType(parameter.Type, expected));

    private static bool IsPeerAssembly(IAssemblySymbol assembly, string expected) {
        var name = assembly.Name;

        return string.Equals(name, expected, StringComparison.Ordinal) ||
            name.StartsWith(expected + ".", StringComparison.Ordinal);
    }

    private static bool ContainsPeerType(ITypeSymbol? type, string expected) {
        if(type is null) {
            return false;
        }

        if(IsInNamespace(type.ContainingNamespace, expected)) {
            return true;
        }

        if(type is IArrayTypeSymbol array) {
            return ContainsPeerType(array.ElementType, expected);
        }

        if(type is INamedTypeSymbol named) {
            foreach(var argument in named.TypeArguments) {
                if(ContainsPeerType(argument, expected)) {
                    return true;
                }
            }
        }

        return false;
    }

    private static bool HasAttribute(ISymbol symbol, string expectedNamespace, string attributeName) {
        foreach(var attribute in symbol.GetAttributes()) {
            var attributeClass = attribute.AttributeClass;

            if(attributeClass is not null &&
               string.Equals(attributeClass.Name, attributeName, StringComparison.Ordinal) &&
               IsInNamespace(attributeClass.ContainingNamespace, expectedNamespace)) {
                return true;
            }
        }

        return false;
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
