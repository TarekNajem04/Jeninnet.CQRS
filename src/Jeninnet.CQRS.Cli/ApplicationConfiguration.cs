//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//

using Jeninnet.CQRS.Configuration;

namespace Jeninnet.CQRS.Cli;

/// <summary>Loads an optional application-provided configuration report.</summary>
public static class ApplicationConfiguration {
    /// <summary>Finds the first public report provider with a parameterless constructor.</summary>
    public static ICqrsConfigurationReport? TryLoad(AssemblyInspection inspection, out string? error) {
        ArgumentNullException.ThrowIfNull(inspection);
        error = null;

        var providerType = inspection.Types
            .Where(static type => type is { IsClass: true, IsAbstract: false })
            .Where(static type => type.IsPublic || type.IsNestedPublic)
            .Where(static type => typeof(ICqrsConfigurationReportProvider).IsAssignableFrom(type))
            .OrderBy(static type => type.FullName, StringComparer.Ordinal)
            .FirstOrDefault();

        if(providerType is null) {
            return null;
        }

        try {
            return ((ICqrsConfigurationReportProvider)Activator.CreateInstance(providerType)!).GetReport();
        }
        catch(Exception exception) {
            error = $"Configuration report provider '{providerType.Name}' failed: {exception.Message}";
            return null;
        }
    }
}
