//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//

using System.Text.Json;
using Jeninnet.CQRS.Diagnostics;

namespace Jeninnet.CQRS.Tests;

[TestClass]
public sealed class ObservabilityAssetTests {
    [TestMethod]
    public void Grafana_Dashboard_Is_Valid_And_Uses_Documented_Metrics() {
        var path = AssetPath("observability", "grafana", "cqrs-dashboard.json");
        MSTestAssertions.That(() => File.Exists(path).Should().BeTrue());

        var text = File.ReadAllText(path);
        using var document = JsonDocument.Parse(text);
        MSTestAssertions.That(() => document.RootElement.GetProperty("panels").GetArrayLength().Should().BeGreaterThan(0));
        MSTestAssertions.That(() => text.Should().Contain("dispatch_duration_count"));
        MSTestAssertions.That(() => text.Should().Contain("cqrs_outbox_pending"));
        MSTestAssertions.That(() => text.Should().Contain("cqrs_deadletter_count"));
    }

    [TestMethod]
    public void Prometheus_Alerts_Exist() {
        var path = AssetPath("observability", "prometheus", "cqrs-alerts.yml");
        MSTestAssertions.That(() => File.Exists(path).Should().BeTrue());
        MSTestAssertions.That(() => File.ReadAllText(path).Should().Contain("CqrsOutboxBacklog"));
    }

    [TestMethod]
    public void Metric_Catalogue_Rejects_High_Cardinality_Labels() {
        MSTestAssertions.That(() => CqrsObservability.Metrics.Should().Contain(metric => metric.Name == CqrsDiagnosticNames.DISPATCH_DURATION));
        MSTestAssertions.That(() => CqrsObservability.IsMetricLabelAllowed(CqrsDiagnosticNames.REQUEST_TYPE_TAG).Should().BeTrue());
        MSTestAssertions.That(() => CqrsObservability.IsMetricLabelAllowed(CqrsDiagnosticNames.CORRELATION_ID_TAG).Should().BeFalse());
        MSTestAssertions.That(() => CqrsObservability.IsMetricLabelAllowed(CqrsDiagnosticNames.SAGA_ID_TAG).Should().BeFalse());
    }

    private static string AssetPath(params string[] segments) =>
        Path.GetFullPath(Path.Combine([AppContext.BaseDirectory, "..", "..", "..", "..", "..", .. segments]));
}
