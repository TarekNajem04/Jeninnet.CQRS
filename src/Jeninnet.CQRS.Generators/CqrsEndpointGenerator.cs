//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//
#pragma warning disable RS1038 // Compiler extensions should be implemented in assemblies with compiler-provided references
#pragma warning disable RS2008 // Analyzer release tracking is handled by the package versioning
namespace Jeninnet.CQRS.Generators;

/// <summary>
/// Generates explicit minimal-API mappings for classes decorated with
/// <c>Jeninnet.CQRS.AspNetCore.CqrsEndpointAttribute</c>. The generated method calls the existing
/// CQRS endpoint helpers and attaches route, OpenAPI, authorization, tenant, and idempotency
/// metadata at compile time.
/// </summary>
[Generator(LanguageNames.CSharp)]
public sealed class CqrsEndpointGenerator : IIncrementalGenerator {
    private static readonly SymbolDisplayFormat _qualifiedNullableFormat =
        SymbolDisplayFormat.FullyQualifiedFormat.WithMiscellaneousOptions(
            SymbolDisplayFormat.FullyQualifiedFormat.MiscellaneousOptions
            | SymbolDisplayMiscellaneousOptions.IncludeNullableReferenceTypeModifier);
    private const string AttributeName = "Jeninnet.CQRS.AspNetCore.CqrsEndpointAttribute";
    private const string CommandInterface = "ICommand";
    private const string QueryInterface = "IQuery";
    private const string StreamInterface = "IStreamQuery";

    private static readonly DiagnosticDescriptor _invalidDeclaration = new(
        "CQRS0004",
        "Invalid CQRS endpoint declaration",
        "Endpoint '{0}' cannot be generated: {1}",
        "Jeninnet.CQRS.Endpoints",
        DiagnosticSeverity.Error,
        isEnabledByDefault: true);

    /// <summary>Registers the endpoint generation pipeline.</summary>
    /// <param name="context">The incremental generator context.</param>
    public void Initialize(IncrementalGeneratorInitializationContext context) {
        var endpoints = context.SyntaxProvider
            .CreateSyntaxProvider(
                predicate: static (node, _) => node is ClassDeclarationSyntax { AttributeLists.Count: > 0 },
                transform: static (syntaxContext, _) => GetEndpoint(syntaxContext))
            .Where(static endpoint => endpoint is not null);

        context.RegisterSourceOutput(endpoints.Collect(), static (production, models) =>
            Execute(production, models!));
    }

    private static EndpointModel? GetEndpoint(GeneratorSyntaxContext context) {
        var declaration = (ClassDeclarationSyntax)context.Node;
        var symbol = context.SemanticModel.GetDeclaredSymbol(declaration);

        if(symbol is null) {
            return null;
        }

        var attribute = symbol.GetAttributes()
            .FirstOrDefault(static item => item.AttributeClass?.ToDisplayString() == AttributeName);

        if(attribute is null) {
            return null;
        }

        var location = symbol.Locations.FirstOrDefault();
        var error = ValidateDeclaration(symbol, declaration);

        if(error is not null) {
            return EndpointModel.Failed(symbol, location, error);
        }

        if(attribute.ConstructorArguments.Length < 3 ||
           attribute.ConstructorArguments[0].Value is not INamedTypeSymbol requestType ||
           attribute.ConstructorArguments[1].Value is not string httpMethod ||
           attribute.ConstructorArguments[2].Value is not string pattern) {
            return EndpointModel.Failed(symbol, location, "the attribute requires a request type, HTTP method, and route pattern");
        }

        if(!TryDescribeRequest(requestType, out var kind, out var resultType, out var requestError)) {
            return EndpointModel.Failed(symbol, location, requestError ?? "the request type could not be described");
        }

        if(!IsAccessible(requestType) || (resultType is INamedTypeSymbol namedResult && !IsAccessible(namedResult))) {
            return EndpointModel.Failed(symbol, location, "the request and response types must be accessible from generated code");
        }

        if(symbol.GetMembers("Map").OfType<IMethodSymbol>().Any()) {
            return EndpointModel.Failed(symbol, location, "the partial class already declares a Map method");
        }

        var name = ReadString(attribute, "Name") ?? requestType.Name;
        var summary = ReadString(attribute, "Summary");
        var description = ReadString(attribute, "Description");
        var tag = ReadString(attribute, "Tag");
        var authorizationPolicy = ReadString(attribute, "AuthorizationPolicy");
        var tenantHeader = ReadString(attribute, "TenantHeader") ?? "X-Tenant-Id";
        var idempotencyHeader = ReadString(attribute, "IdempotencyHeader") ?? "Idempotency-Key";

        return new EndpointModel(
            HintName: BuildHintName(symbol),
            Namespace: symbol.ContainingNamespace.IsGlobalNamespace ? string.Empty : symbol.ContainingNamespace.ToDisplayString(),
            ClassName: symbol.Name,
            Accessibility: symbol.DeclaredAccessibility == Accessibility.Public ? "public" : "internal",
            HttpMethod: httpMethod,
            Pattern: pattern,
            RequestType: requestType.ToDisplayString(_qualifiedNullableFormat),
            ResultType: resultType?.ToDisplayString(_qualifiedNullableFormat),
            Kind: kind,
            Name: name,
            Summary: summary,
            Description: description,
            Tag: tag,
            RequireAuthorization: ReadBoolean(attribute, "RequireAuthorization"),
            AuthorizationPolicy: authorizationPolicy,
            TenantScoped: ReadBoolean(attribute, "TenantScoped"),
            TenantHeader: tenantHeader,
            Idempotent: ReadBoolean(attribute, "Idempotent"),
            IdempotencyHeader: idempotencyHeader,
            Error: null,
            Location: location);
    }

    private static string? ValidateDeclaration(INamedTypeSymbol symbol, ClassDeclarationSyntax declaration) {
        if(symbol.ContainingType is not null) {
            return "nested endpoint classes are not supported";
        }

        if(!symbol.IsStatic) {
            return "the endpoint class must be static";
        }

        if(symbol.TypeParameters.Length > 0) {
            return "the endpoint class cannot be generic";
        }

        if(!declaration.Modifiers.Any(SyntaxKind.PartialKeyword)) {
            return "the endpoint class must be partial";
        }

        if(symbol.DeclaredAccessibility is not (Accessibility.Public or Accessibility.Internal)) {
            return "the endpoint class must be public or internal";
        }

        return null;
    }

    private static bool TryDescribeRequest(
        INamedTypeSymbol requestType,
        out EndpointKind kind,
        out ITypeSymbol? resultType,
        out string? error) {
        kind = EndpointKind.VoidCommand;
        resultType = null;
        error = null;

        if(requestType.IsAbstract || requestType.IsStatic || requestType.IsRefLikeType ||
           requestType.TypeParameters.Length > 0 ||
           requestType.TypeKind is not (TypeKind.Class or TypeKind.Struct)) {
            error = "the request type must be a concrete class or struct";
            return false;
        }

        foreach(var contract in requestType.AllInterfaces) {
            if(contract.Name == StreamInterface && contract.TypeArguments.Length == 1) {
                kind = EndpointKind.Stream;
                resultType = contract.TypeArguments[0];

                return true;
            }

            if(contract.Name == QueryInterface && contract.TypeArguments.Length == 1) {
                kind = EndpointKind.Query;
                resultType = contract.TypeArguments[0];

                return true;
            }

            if(contract.Name == CommandInterface && contract.TypeArguments.Length == 1) {
                kind = EndpointKind.Command;
                resultType = contract.TypeArguments[0];

                return true;
            }

            if(contract.Name == CommandInterface && contract.TypeArguments.Length == 0) {
                kind = EndpointKind.VoidCommand;

                return true;
            }
        }

        error = "the request type must implement ICommand, ICommand<T>, IQuery<T>, or IStreamQuery<T>";
        return false;
    }

    private static void Execute(SourceProductionContext context, ImmutableArray<EndpointModel?> models) {
        foreach(var model in models) {
            if(model is null) {
                continue;
            }

            if(model.Error is not null) {
                context.ReportDiagnostic(Diagnostic.Create(
                    _invalidDeclaration,
                    model.Location ?? Location.None,
                    model.ClassName,
                    model.Error));

                continue;
            }

            context.AddSource($"{model.HintName}.CqrsEndpoint.g.cs", SourceText.From(BuildSource(model), Encoding.UTF8));
        }
    }

    private static string BuildSource(EndpointModel model) {
        var builder = new StringBuilder();
        builder.AppendLine("// <auto-generated/>");
        builder.AppendLine("#nullable enable");
        builder.AppendLine("#pragma warning disable CS8600, CS8601, CS8602, CS8603, CS8604, CS1591");
        builder.AppendLine("using Microsoft.AspNetCore.Builder;");
        builder.AppendLine("using Microsoft.AspNetCore.Routing;");
        builder.AppendLine("using Jeninnet.CQRS.AspNetCore;");

        if(model.Namespace.Length > 0) {
            builder.AppendLine();
            builder.AppendLine($"namespace {model.Namespace};");
        }

        builder.AppendLine();
        builder.AppendLine($"{model.Accessibility} static partial class {model.ClassName} {{");
        builder.AppendLine("    /// <summary>Maps this endpoint and attaches its compile-time metadata.</summary>");
        builder.AppendLine("    /// <param name=\"endpoints\">The endpoint route builder.</param>");
        builder.AppendLine("    /// <returns>The route handler builder for further conventions.</returns>");
        builder.AppendLine("    public static RouteHandlerBuilder Map(this IEndpointRouteBuilder endpoints) {");
        builder.AppendLine("        global::System.ArgumentNullException.ThrowIfNull(endpoints);");
        builder.Append("        var builder = endpoints.");

        switch(model.Kind) {
            case EndpointKind.Command:
                builder.Append($"MapCqrsCommand<{model.RequestType}, {model.ResultType}>");
                break;
            case EndpointKind.VoidCommand:
                builder.Append($"MapCqrsCommand<{model.RequestType}>");
                break;
            case EndpointKind.Query:
                builder.Append($"MapCqrsQuery<{model.RequestType}, {model.ResultType}>");
                break;
            case EndpointKind.Stream:
                builder.Append($"MapCqrsStream<{model.RequestType}, {model.ResultType}>");
                break;
        }

        builder.AppendLine($"({Quote(model.Pattern)}, {Quote(model.HttpMethod)});");
        builder.AppendLine($"        builder.WithName({Quote(model.Name)});");

        if(model.Summary is not null) {
            builder.AppendLine($"        builder.WithSummary({Quote(model.Summary)});");
        }

        if(model.Description is not null) {
            builder.AppendLine($"        builder.WithDescription({Quote(model.Description)});");
        }

        if(model.Tag is not null) {
            builder.AppendLine($"        builder.WithTags({Quote(model.Tag)});");
        }

        if(!string.IsNullOrWhiteSpace(model.AuthorizationPolicy)) {
            builder.AppendLine($"        builder.RequireAuthorization({Quote(model.AuthorizationPolicy!)});");
        } else if(model.RequireAuthorization) {
            builder.AppendLine("        builder.RequireAuthorization();");
        }

        if(model.TenantScoped) {
            builder.AppendLine($"        builder.WithMetadata(new CqrsTenantMetadata({Quote(model.TenantHeader)}));");
        }

        if(model.Idempotent) {
            builder.AppendLine($"        builder.WithMetadata(new CqrsIdempotencyMetadata({Quote(model.IdempotencyHeader)}));");
        }

        builder.AppendLine("        return builder;");
        builder.AppendLine("    }");
        builder.AppendLine("}");

        return builder.ToString();
    }

    private static string? ReadString(AttributeData attribute, string name) {
        foreach(var argument in attribute.NamedArguments) {
            if(argument.Key == name && argument.Value.Value is string value && !string.IsNullOrWhiteSpace(value)) {
                return value;
            }
        }

        return null;
    }

    private static bool ReadBoolean(AttributeData attribute, string name) {
        foreach(var argument in attribute.NamedArguments) {
            if(argument.Key == name && argument.Value.Value is bool value) {
                return value;
            }
        }

        return false;
    }

    private static bool IsAccessible(INamedTypeSymbol type) {
        if(type.DeclaredAccessibility is not (Accessibility.Public or Accessibility.Internal or Accessibility.ProtectedOrInternal)) {
            return false;
        }

        return type.ContainingType is null || IsAccessible(type.ContainingType);
    }

    private static string BuildHintName(INamedTypeSymbol symbol) =>
        symbol.ToDisplayString(_qualifiedNullableFormat)
            .Replace("global::", string.Empty)
            .Replace('.', '_')
            .Replace('+', '_') + "_Endpoint";

    private static string Quote(string value) =>
        SymbolDisplay.FormatLiteral(value, quote: true);
}

internal enum EndpointKind {
    Command,
    VoidCommand,
    Query,
    Stream,
}

internal sealed record EndpointModel(
    string HintName,
    string Namespace,
    string ClassName,
    string Accessibility,
    string HttpMethod,
    string Pattern,
    string RequestType,
    string? ResultType,
    EndpointKind Kind,
    string Name,
    string? Summary,
    string? Description,
    string? Tag,
    bool RequireAuthorization,
    string? AuthorizationPolicy,
    bool TenantScoped,
    string TenantHeader,
    bool Idempotent,
    string IdempotencyHeader,
    string? Error,
    Location? Location) {
    public static EndpointModel Failed(INamedTypeSymbol symbol, Location? location, string error) => new(
        HintName: string.Empty,
        Namespace: string.Empty,
        ClassName: symbol.Name,
        Accessibility: "internal",
        HttpMethod: string.Empty,
        Pattern: string.Empty,
        RequestType: string.Empty,
        ResultType: null,
        Kind: EndpointKind.VoidCommand,
        Name: symbol.Name,
        Summary: null,
        Description: null,
        Tag: null,
        RequireAuthorization: false,
        AuthorizationPolicy: null,
        TenantScoped: false,
        TenantHeader: string.Empty,
        Idempotent: false,
        IdempotencyHeader: string.Empty,
        Error: error,
        Location: location);
}
