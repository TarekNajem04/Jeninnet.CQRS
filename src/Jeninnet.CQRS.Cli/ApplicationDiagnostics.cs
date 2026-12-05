//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//

using System.Reflection;
using Jeninnet.CQRS.Diagnostics;

namespace Jeninnet.CQRS.Cli;

/// <summary>Loads the optional application-provided diagnostics provider.</summary>
public static class ApplicationDiagnostics {
    /// <summary>
    /// Finds the first public, concrete <see cref="ICqrsApplicationDiagnostics"/> type with a
    /// parameterless constructor and invokes it.
    /// </summary>
    public static CqrsApplicationDescription? TryLoad(AssemblyInspection inspection, out string? error) {
        ArgumentNullException.ThrowIfNull(inspection);
        error = null;

        var providerType = inspection.Types
            .Where(static type => type is { IsClass: true, IsAbstract: false })
            .Where(static type => type.IsPublic || type.IsNestedPublic)
            .Where(static type => typeof(ICqrsApplicationDiagnostics).IsAssignableFrom(type))
            .OrderBy(static type => type.FullName, StringComparer.Ordinal)
            .FirstOrDefault();

        if(providerType is null) {
            return null;
        }

        try {
            var provider = (ICqrsApplicationDiagnostics)Activator.CreateInstance(providerType)!;
            return provider.Describe();
        }
        catch(Exception exception) {
            error = $"Diagnostics provider '{providerType.Name}' failed: {exception.Message}";
            return null;
        }
    }

    /// <summary>Finds the first public <see cref="ICqrsRoutingDiagnostics"/> with a parameterless constructor.</summary>
    public static ICqrsRoutingDiagnostics? TryLoadRouting(AssemblyInspection inspection, out string? error) {
        ArgumentNullException.ThrowIfNull(inspection);
        error = null;

        var providerType = inspection.Types
            .Where(static type => type is { IsClass: true, IsAbstract: false })
            .Where(static type => type.IsPublic || type.IsNestedPublic)
            .Where(static type => typeof(ICqrsRoutingDiagnostics).IsAssignableFrom(type))
            .OrderBy(static type => type.FullName, StringComparer.Ordinal)
            .FirstOrDefault();

        if(providerType is null) {
            return null;
        }

        try {
            return (ICqrsRoutingDiagnostics)Activator.CreateInstance(providerType)!;
        }
        catch(Exception exception) {
            error = $"Routing diagnostics provider '{providerType.Name}' failed: {exception.Message}";
            return null;
        }
    }
}
