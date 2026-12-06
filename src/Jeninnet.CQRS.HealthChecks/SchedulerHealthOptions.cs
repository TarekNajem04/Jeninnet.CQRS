//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//
namespace Jeninnet.CQRS.HealthChecks;

/// <summary>Due-backlog thresholds for the scheduler health check.</summary>
public sealed class SchedulerHealthOptions {
    /// <summary>Gets or sets the due count at which health becomes degraded. Defaults to 100.</summary>
    public int DueDegraded { get; set; } = 100;

    /// <summary>Gets or sets the due count at which health becomes unhealthy. Defaults to 1000.</summary>
    public int DueUnhealthy { get; set; } = 1000;

    /// <summary>
    /// Gets or sets the age at which a scheduler leader that has not renewed is degraded. Defaults
    /// to 90 seconds. An expired lease is always unhealthy.
    /// </summary>
    public TimeSpan LeaderStaleAfter { get; set; } = TimeSpan.FromSeconds(90);
}
