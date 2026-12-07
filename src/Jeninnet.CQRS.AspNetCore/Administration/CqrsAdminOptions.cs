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
    /// When enabled, <see cref="AuthorizationPolicy"/> or <see cref="RequiredRoles"/> must also be
    /// set; remote access without an authorization requirement is rejected at mapping time.
    /// </summary>
    public bool AllowRemote { get; set; }

    /// <summary>
    /// Gets or sets the named ASP.NET Core authorization policy required for the whole dashboard.
    /// The policy must be registered in the application's authorization options. When omitted and
    /// <see cref="RequiredRoles"/> is empty, the dashboard is loopback-only.
    /// </summary>
    public string? AuthorizationPolicy { get; set; }

    /// <summary>
    /// Gets or sets the roles that may access the dashboard. Any listed role satisfies the role
    /// requirement; when both a policy and roles are set, both requirements apply. Default is empty.
    /// </summary>
    public string[] RequiredRoles { get; set; } = [];

    /// <summary>
    /// Gets or sets whether the dead-letter replay POST validates an antiforgery token. Default is
    /// false for loopback development. Enable it when cookie authentication is used; bearer-token
    /// APIs do not need CSRF protection. Requires <c>AddAntiforgery()</c>.
    /// </summary>
    public bool RequireAntiforgeryToken { get; set; }

    /// <summary>
    /// Gets or sets whether the explicit dead-letter replay endpoint is enabled. Default is false.
    /// Replay mutates delivery state and remains at-least-once.
    /// </summary>
    public bool EnableDeadLetterReplay { get; set; }

    /// <summary>
    /// Gets or sets whether machine-declared saga actions may be listed and executed. Default is
    /// false. Enabling this does not invent actions: the saga machine must declare each retry,
    /// terminate, or compensate operation, and every execution is audited.
    /// </summary>
    public bool EnableSagaActions { get; set; }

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
