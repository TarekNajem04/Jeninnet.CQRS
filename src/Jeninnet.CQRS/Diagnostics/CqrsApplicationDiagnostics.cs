//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//

namespace Jeninnet.CQRS.Diagnostics;

/// <summary>One handler in an application diagnostics report.</summary>
public sealed record CqrsDiagnosticHandler(string Handler, string Message, string? Result, string Kind);

/// <summary>One local route in an application diagnostics report.</summary>
public sealed record CqrsDiagnosticRoute(string Message, string Status, IReadOnlyList<string> Handlers, string? Explanation = null);

/// <summary>One registered component (transport, store, behavior, or serializer).</summary>
public sealed record CqrsDiagnosticComponent(string Name, string Kind, string Status, string? Detail = null);

/// <summary>Read-only description of a CQRS application, suitable for CLI diagnostics.</summary>
public sealed record CqrsApplicationDescription(
    string ApplicationName,
    IReadOnlyList<CqrsDiagnosticHandler> Handlers,
    IReadOnlyList<CqrsDiagnosticRoute> Routes,
    IReadOnlyList<CqrsDiagnosticComponent> Components,
    IReadOnlyList<string> Warnings);

/// <summary>
/// Implemented by an application assembly to expose runtime diagnostics without starting the host.
/// Implementations must be public, non-abstract, and have a public parameterless constructor.
/// </summary>
public interface ICqrsApplicationDiagnostics {
    /// <summary>Returns the application description. The method must be read-only.</summary>
    CqrsApplicationDescription Describe();
}
