//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//

namespace Jeninnet.CQRS.AspNetCore.Administration;

/// <summary>Options for the read-only CQRS administration dashboard and API.</summary>
public sealed class CqrsAdminOptions {
    /// <summary>
    /// Gets or sets the route prefix. Default is <c>/_cqrs/admin</c>. The value must start with
    /// <c>/</c> and must not be the root path.
    /// </summary>
    public string PathPrefix { get; set; } = "/_cqrs/admin";

    /// <summary>
    /// Gets or sets whether non-loopback callers may reach the dashboard. Default is false.
    /// Enable only behind an authenticated reverse proxy or an explicit authorization policy.
    /// </summary>
    public bool AllowRemote { get; set; }

    /// <summary>
    /// Gets or sets whether the explicit dead-letter replay endpoint is enabled. Default is false.
    /// Replay mutates delivery state and remains at-least-once.
    /// </summary>
    public bool EnableDeadLetterReplay { get; set; }

    /// <summary>
    /// Gets or sets whether detail endpoints may return payloads when the caller also passes
    /// <c>includePayload=true</c>. Default is false. Headers are always redacted.
    /// </summary>
    public bool AllowPayloadInspection { get; set; }

    /// <summary>Gets or sets the default page size. Default is 50.</summary>
    public int DefaultLimit { get; set; } = 50;

    /// <summary>Gets or sets the maximum accepted page size. Default is 200.</summary>
    public int MaxLimit { get; set; } = 200;

    /// <summary>
    /// Gets or sets the age at which an active saga is considered stuck. Default is ten minutes;
    /// terminal states never count.
    /// </summary>
    public TimeSpan SagaStuckAfter { get; set; } = TimeSpan.FromMinutes(10);

    /// <summary>Gets or sets the maximum number of timeline entries returned. Default is 200.</summary>
    public int TimelineLimit { get; set; } = 200;
}
