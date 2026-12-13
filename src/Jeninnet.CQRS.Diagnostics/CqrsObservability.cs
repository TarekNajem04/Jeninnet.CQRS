//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//

namespace Jeninnet.CQRS.Diagnostics;

/// <summary>One metric published by the CQRS runtime.</summary>
public sealed record CqrsMetricInfo(
    string Name,
    string Type,
    string Unit,
    string Cardinality,
    string Description);

/// <summary>Semantic conventions, metric catalogue, and cardinality rules.</summary>
public static class CqrsObservability {
    private const string ObservableGauge = "observable gauge";
    private const string StoreLabel = "store";
    /// <summary>Gets the documented metrics.</summary>
    public static IReadOnlyList<CqrsMetricInfo> Metrics { get; } = [
        new(CqrsDiagnosticNames.DISPATCH_DURATION, "histogram", "ms", "request type + outcome", "Wall-clock time per dispatched request."),
        new(CqrsDiagnosticNames.DISPATCH_ERRORS, "counter", "1", "request type + outcome + exception type", "Requests whose handler threw."),
        new(CqrsDiagnosticNames.DEFERRED_PENDING, ObservableGauge, "rows", StoreLabel, "Deferred messages waiting to run."),
        new(CqrsDiagnosticNames.DEFERRED_OLDEST_DUE_SECONDS, ObservableGauge, "s", StoreLabel, "Age of the oldest due deferred message."),
        new(CqrsDiagnosticNames.OUTBOX_PENDING, ObservableGauge, "rows", StoreLabel, "Outbox rows waiting to publish."),
        new(CqrsDiagnosticNames.OUTBOX_PUBLISHED, "counter", "1", "transport", "Outbox rows published."),
        new(CqrsDiagnosticNames.OUTBOX_FAILED, "counter", "1", "transport", "Outbox publish failures."),
        new(CqrsDiagnosticNames.OUTBOX_LAG_SECONDS, ObservableGauge, "s", "transport", "Age of the oldest pending outbox row."),
        new(CqrsDiagnosticNames.DEADLETTER_COUNT, ObservableGauge, "rows", StoreLabel, "Dead letters waiting for inspection."),
    ];

    /// <summary>Gets the tags that are safe as metric labels.</summary>
    public static IReadOnlyCollection<string> AllowedMetricLabels { get; } = new HashSet<string>(StringComparer.Ordinal) {
        CqrsDiagnosticNames.REQUEST_TYPE_TAG,
        CqrsDiagnosticNames.RESPONSE_TYPE_TAG,
        CqrsDiagnosticNames.OUTCOME_TAG,
        CqrsDiagnosticNames.EXCEPTION_TYPE_TAG,
        CqrsDiagnosticNames.STORE_TAG,
    };

    /// <summary>Gets the tags that must never become metric labels.</summary>
    public static IReadOnlyCollection<string> ForbiddenMetricLabels { get; } = new HashSet<string>(StringComparer.Ordinal) {
        CqrsDiagnosticNames.HANDLER_TAG,
        CqrsDiagnosticNames.TRANSPORT_TAG,
        CqrsDiagnosticNames.TENANT_TAG,
        CqrsDiagnosticNames.SAGA_ID_TAG,
        CqrsDiagnosticNames.CORRELATION_ID_TAG,
        CqrsDiagnosticNames.RETRY_COUNT_TAG,
        CqrsDiagnosticNames.MESSAGING_MESSAGE_ID_TAG,
        "message.id",
        "cqrs.message_id",
    };

    /// <summary>Returns whether a tag can be used as a metric label.</summary>
    public static bool IsMetricLabelAllowed(string tag) {
        Guard.NotNull(tag);

        return AllowedMetricLabels.Contains(tag) && !ForbiddenMetricLabels.Contains(tag);
    }

    /// <summary>Gets the span tags documented for a dispatch.</summary>
    public static IReadOnlyCollection<string> SpanTags { get; } = new HashSet<string>(StringComparer.Ordinal) {
        CqrsDiagnosticNames.REQUEST_TYPE_TAG,
        CqrsDiagnosticNames.RESPONSE_TYPE_TAG,
        CqrsDiagnosticNames.OUTCOME_TAG,
        CqrsDiagnosticNames.EXCEPTION_TYPE_TAG,
        CqrsDiagnosticNames.HANDLER_TAG,
        CqrsDiagnosticNames.TRANSPORT_TAG,
        CqrsDiagnosticNames.TENANT_TAG,
        CqrsDiagnosticNames.SAGA_ID_TAG,
        CqrsDiagnosticNames.CORRELATION_ID_TAG,
        CqrsDiagnosticNames.RETRY_COUNT_TAG,
        CqrsDiagnosticNames.MESSAGE_TYPE_TAG,
        CqrsDiagnosticNames.MESSAGING_OPERATION_TAG,
        CqrsDiagnosticNames.MESSAGING_MESSAGE_ID_TAG,
        CqrsDiagnosticNames.MESSAGING_DESTINATION_TAG,
    };
}
