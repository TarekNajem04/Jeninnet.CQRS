//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//

namespace Jeninnet.CQRS.Diagnostics;

/// <summary>One handler registration in the built graph.</summary>
public sealed record CqrsHandlerRegistration(
    string MessageType,
    string HandlerType,
    string Kind,
    string Lifetime,
    int Order,
    bool IsOpenGeneric = false) {
    /// <summary>Gets the DTO schema version.</summary>
    public int Version { get; init; } = 1;

    /// <summary>Returns a stable, secret-free text line.</summary>
    public string ToText() => $"{Kind} {HandlerType} -> {MessageType} [{Lifetime}] order={Order}";
}

/// <summary>The registration decision for one candidate type.</summary>
public sealed record CqrsHandlerMatch(
    string CandidateType,
    bool Registered,
    string Reason,
    IReadOnlyList<CqrsHandlerRegistration> Registrations,
    string? Rule = null) {
    /// <summary>Gets the DTO schema version.</summary>
    public int Version { get; init; } = 1;

    /// <summary>Returns a stable, secret-free text block.</summary>
    public string ToText() =>
        $"{CandidateType}: {(Registered ? "registered" : "not registered")} - {Reason}"
        + (Rule is null ? string.Empty : $" (rule: {Rule})");
}

/// <summary>One routing explanation: destinations, source chain, and skips.</summary>
public sealed record CqrsRouteExplanation(
    string MessageType,
    string Status,
    IReadOnlyList<string> Destinations,
    IReadOnlyList<string> SourceChain,
    IReadOnlyList<string> SkippedSources,
    string? Reason = null) {
    /// <summary>Gets the DTO schema version.</summary>
    public int Version { get; init; } = 1;

    /// <summary>Returns a stable, secret-free text block.</summary>
    public string ToText() {
        var destinations = Destinations.Count == 0 ? "(none)" : string.Join(", ", Destinations);
        var sources = SourceChain.Count == 0 ? "(none)" : string.Join(" -> ", SourceChain);
        var skipped = SkippedSources.Count == 0 ? "(none)" : string.Join(", ", SkippedSources);

        return $"{MessageType}: {Status}; destinations={destinations}; sources={sources}; skipped={skipped}"
            + (Reason is null ? string.Empty : $"; reason={Reason}");
    }
}

/// <summary>A topology summary for the whole built graph.</summary>
public sealed record CqrsTopologySummary(
    IReadOnlyList<CqrsHandlerRegistration> Handlers,
    IReadOnlyList<CqrsRouteExplanation> Routes,
    IReadOnlyList<string> Components,
    bool OutboxEnrolled) {
    /// <summary>Gets the DTO schema version.</summary>
    public int Version { get; init; } = 1;

    /// <summary>Returns a stable, secret-free text block.</summary>
    public string ToText() {
        var lines = new List<string> {
            $"handlers: {Handlers.Count}",
            $"routes: {Routes.Count}",
            $"outbox: {(OutboxEnrolled ? "enrolled" : "not enrolled")}",
            $"components: {(Components.Count == 0 ? "(none)" : string.Join(", ", Components))}",
        };
        lines.AddRange(Handlers.Select(static handler => handler.ToText()));
        lines.AddRange(Routes.Select(static route => route.ToText()));

        return string.Join(Environment.NewLine, lines);
    }
}

/// <summary>Explains handler discovery from the built registration graph.</summary>
public interface ICqrsRegistrationDiagnostics {
    /// <summary>Gets every discovered handler in registration order.</summary>
    IReadOnlyList<CqrsHandlerRegistration> Handlers { get; }

    /// <summary>Gets handlers whose message type matches <paramref name="messageType"/>.</summary>
    IReadOnlyList<CqrsHandlerRegistration> HandlersFor(Type messageType);

    /// <summary>Explains whether a candidate type is registered and why.</summary>
    CqrsHandlerMatch Explain(Type candidateType);
}

/// <summary>Explains local and transport routing from the built registration graph.</summary>
public interface ICqrsRoutingDiagnostics {
    /// <summary>Returns the subscriptions for one message type.</summary>
    IReadOnlyList<CqrsRouteExplanation> PreviewSubscriptions(Type messageType);

    /// <summary>Returns the route explanation for one message type.</summary>
    CqrsRouteExplanation ExplainRouting(Type messageType);

    /// <summary>Returns the full topology summary.</summary>
    CqrsTopologySummary DescribeTopology();
}
