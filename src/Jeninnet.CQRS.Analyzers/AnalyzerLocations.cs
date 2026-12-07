//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//
namespace Jeninnet.CQRS.Analyzers;

internal static class AnalyzerLocations {
    internal static Location Identifier(INamedTypeSymbol type) {
        foreach(var reference in type.DeclaringSyntaxReferences) {
            if(reference.GetSyntax() is TypeDeclarationSyntax declaration) {
                return declaration.Identifier.GetLocation();
            }
        }

        return type.Locations.Length > 0 ? type.Locations[0] : Location.None;
    }

    internal static Location Identifier(IMethodSymbol method) {
        foreach(var reference in method.DeclaringSyntaxReferences) {
            if(reference.GetSyntax() is MethodDeclarationSyntax declaration) {
                return declaration.Identifier.GetLocation();
            }
        }

        return method.Locations.Length > 0 ? method.Locations[0] : Location.None;
    }
}
