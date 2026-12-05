//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//

using Jeninnet.CQRS.Configuration;

namespace Jeninnet.CQRS.HealthChecks;

/// <summary>Health check that aggregates the CQRS configuration report.</summary>
public sealed class CqrsConfigurationHealthCheck(ICqrsConfigurationValidator validator) : IHealthCheck {
    private readonly ICqrsConfigurationValidator _validator = validator ?? throw new ArgumentNullException(nameof(validator));

    /// <inheritdoc />
    public Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default) {
        var report = _validator.Validate();
        var data = new Dictionary<string, object> {
            ["findings"] = report.Findings.Count,
            ["errors"] = report.Findings.Count(static finding => finding.Severity == CqrsConfigurationSeverity.Error),
            ["warnings"] = report.Findings.Count(static finding => finding.Severity == CqrsConfigurationSeverity.Warning),
        };

        return Task.FromResult(report.IsValid
            ? HealthCheckResult.Healthy("CQRS configuration is valid.", data)
            : HealthCheckResult.Unhealthy(report.ToText(), data: data));
    }
}
