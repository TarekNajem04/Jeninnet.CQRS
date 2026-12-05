//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//

using Jeninnet.CQRS.Administration;

namespace Jeninnet.CQRS.Cli;

/// <summary>Loads the optional application-provided admin store provider.</summary>
public static class ApplicationAdminStores {
    /// <summary>Finds and invokes the first public provider with a parameterless constructor.</summary>
    public static ICqrsAdminStoreProvider? TryLoad(AssemblyInspection inspection, out string? error) {
        ArgumentNullException.ThrowIfNull(inspection);
        error = null;

        var providerType = inspection.Types
            .Where(static type => type is { IsClass: true, IsAbstract: false })
            .Where(static type => type.IsPublic || type.IsNestedPublic)
            .Where(static type => typeof(ICqrsAdminStoreProvider).IsAssignableFrom(type))
            .OrderBy(static type => type.FullName, StringComparer.Ordinal)
            .FirstOrDefault();

        if(providerType is null) {
            return null;
        }

        try {
            return (ICqrsAdminStoreProvider)Activator.CreateInstance(providerType)!;
        }
        catch(Exception exception) {
            error = $"Admin store provider '{providerType.Name}' failed: {exception.Message}";
            return null;
        }
    }
}
