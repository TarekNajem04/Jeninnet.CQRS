//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//

namespace Jeninnet.CQRS.AspNetCore.Administration;

/// <summary>Registration helpers for the read-only CQRS administration dashboard.</summary>
public static class CqrsAdminServiceCollectionExtensions {
    /// <summary>
    /// Registers the dashboard options. Call this before mapping the endpoints. The dashboard is
    /// not enabled until <see cref="CqrsAdminEndpointRouteBuilderExtensions.MapCqrsAdminDashboard(IEndpointRouteBuilder)"/>
    /// is called.
    /// </summary>
    /// <param name="services">The service collection.</param>
    /// <param name="configure">Optional configuration of <see cref="CqrsAdminOptions"/>.</param>
    /// <returns>The updated service collection.</returns>
    public static IServiceCollection AddCqrsAdminDashboard(this IServiceCollection services, Action<CqrsAdminOptions>? configure = null) {
        ArgumentNullException.ThrowIfNull(services);

        services.AddOptions<CqrsAdminOptions>();
        if(configure is not null) {
            services.Configure(configure);
        }

        return services;
    }
}

/// <summary>Read-only minimal-API dashboard over the CQRS admin stores.</summary>
public static class CqrsAdminEndpointRouteBuilderExtensions {
    private const string DefaultActor = "cqrs-admin-api";

    /// <summary>
    /// Maps the dashboard using the registered <see cref="CqrsAdminOptions"/>. The returned route
    /// group composes with authorization conventions such as <c>RequireAuthorization</c>.
    /// </summary>
    /// <param name="endpoints">The endpoint route builder.</param>
    /// <returns>The route group.</returns>
    public static RouteGroupBuilder MapCqrsAdminDashboard(this IEndpointRouteBuilder endpoints) {
        ArgumentNullException.ThrowIfNull(endpoints);

        var options = endpoints.ServiceProvider.GetService<IOptions<CqrsAdminOptions>>()?.Value ?? new CqrsAdminOptions();
        return endpoints.MapCqrsAdminDashboard(options);
    }

    /// <summary>
    /// Maps the dashboard with explicit options. The dashboard is loopback-only by default and
    /// never returns payloads unless <see cref="CqrsAdminOptions.AllowPayloadInspection"/> is enabled.
    /// </summary>
    /// <param name="endpoints">The endpoint route builder.</param>
    /// <param name="options">The dashboard options.</param>
    /// <returns>The route group.</returns>
    public static RouteGroupBuilder MapCqrsAdminDashboard(this IEndpointRouteBuilder endpoints, CqrsAdminOptions options) {
        ArgumentNullException.ThrowIfNull(endpoints);
        ArgumentNullException.ThrowIfNull(options);
        Validate(options);

        var group = endpoints.MapGroup(NormalizePrefix(options.PathPrefix));

        group.AddEndpointFilter(async (context, next) => {
            var httpContext = context.HttpContext;
            httpContext.Response.Headers["Cache-Control"] = "no-store";
            httpContext.Response.Headers["X-Content-Type-Options"] = "nosniff";

            var remote = httpContext.Connection.RemoteIpAddress;
            if(!options.AllowRemote && remote is not null && !IPAddress.IsLoopback(remote)) {
                return Results.Problem(
                    statusCode: StatusCodes.Status403Forbidden,
                    title: "The CQRS admin dashboard is loopback-only.",
                    detail: "Enable CqrsAdminOptions.AllowRemote only behind an authenticated proxy or an explicit authorization policy.");
            }

            return await next(context).ConfigureAwait(false);
        });

        group.MapGet("/", ServePage);

        group.MapGet("/api/snapshot", async (HttpContext context) => {
            if(!TryBuildFilter(context, options, out var filter, out var error)) {
                return error;
            }

            var services = context.RequestServices;
            var cancellationToken = context.RequestAborted;

            var outbox = services.GetService<IOutboxAdminStore>();
            IReadOnlyList<CqrsAdminSummary> outboxRows = outbox is null
                ? []
                : (await outbox.ListAsync(filter, cancellationToken).ConfigureAwait(false)).Select(Project).ToList();

            var deadLetters = services.GetService<IDeadLetterAdminStore>();
            IReadOnlyList<CqrsAdminSummary> deadLetterRows = deadLetters is null
                ? []
                : (await deadLetters.ListAsync(filter, cancellationToken).ConfigureAwait(false)).Select(Project).ToList();

            var deferred = services.GetService<IDeferredAdminStore>();
            IReadOnlyList<CqrsAdminSummary> deferredRows = deferred is null
                ? []
                : (await deferred.ListAsync(filter, cancellationToken).ConfigureAwait(false)).Select(Project).ToList();

            var sagas = services.GetService<ISagaAdminStore>();
            IReadOnlyList<CqrsAdminSummary> sagaRows = sagas is null
                ? []
                : (await sagas.ListAsync(filter, cancellationToken).ConfigureAwait(false)).Select(Project).ToList();

            return Results.Json(new CqrsAdminSnapshot(
                outboxRows,
                deadLetterRows,
                deferredRows,
                sagaRows,
                new CqrsAdminFilterView(
                    filter.TenantId,
                    filter.MessageType,
                    filter.Status,
                    filter.CorrelationId,
                    filter.NewerThanUtc,
                    filter.OlderThanUtc,
                    filter.Limit,
                    filter.Offset)));
        });

        group.MapGet("/api/outbox/{**key}", async (HttpContext context, string key, bool includePayload = false) => {
            var store = context.RequestServices.GetService<IOutboxAdminStore>();
            if(store is null) {
                return StoreNotRegistered("outbox");
            }

            var details = await store.GetAsync(key, context.RequestAborted).ConfigureAwait(false);
            return details is null
                ? Results.NotFound()
                : Results.Json(Project(details, includePayload, options));
        });

        group.MapGet("/api/dead-letters/{**key}", async (HttpContext context, string key, bool includePayload = false) => {
            var store = context.RequestServices.GetService<IDeadLetterAdminStore>();
            if(store is null) {
                return StoreNotRegistered("dead-letter");
            }

            var details = await store.GetAsync(key, context.RequestAborted).ConfigureAwait(false);
            return details is null
                ? Results.NotFound()
                : Results.Json(Project(details, includePayload, options));
        });

        group.MapGet("/api/deferred/{**key}", async (HttpContext context, string key, bool includePayload = false) => {
            var store = context.RequestServices.GetService<IDeferredAdminStore>();
            if(store is null) {
                return StoreNotRegistered("deferred");
            }

            var details = await store.GetAsync(key, context.RequestAborted).ConfigureAwait(false);
            return details is null
                ? Results.NotFound()
                : Results.Json(Project(details, includePayload, options));
        });

        group.MapGet("/api/sagas/{stateType}/{**id}", async (HttpContext context, string stateType, string id, bool includePayload = false) => {
            var store = context.RequestServices.GetService<ISagaAdminStore>();
            if(store is null) {
                return StoreNotRegistered("saga");
            }

            var details = await store.GetAsync(stateType, id, context.RequestAborted).ConfigureAwait(false);
            return details is null
                ? Results.NotFound()
                : Results.Json(Project(details, includePayload, options));
        });

        group.MapPost("/api/dead-letters/replay", async (HttpContext context, string? key = null) => {
            if(string.IsNullOrWhiteSpace(key)) {
                return Results.Problem(
                    statusCode: StatusCodes.Status400BadRequest,
                    title: "The 'key' query parameter is required.");
            }

            if(!options.EnableDeadLetterReplay) {
                return Results.Problem(
                    statusCode: StatusCodes.Status403Forbidden,
                    title: "Dead-letter replay is disabled.",
                    detail: "Set CqrsAdminOptions.EnableDeadLetterReplay only after confirming the handler is idempotent.");
            }

            var store = context.RequestServices.GetService<IDeadLetterAdminStore>();
            if(store is null) {
                return StoreNotRegistered("dead-letter");
            }

            var actor = context.User.Identity?.Name;
            var result = await store.ReplayAsync(
                string.IsNullOrWhiteSpace(actor) ? DefaultActor : actor,
                key,
                context.RequestAborted).ConfigureAwait(false);

            return Results.Json(result);
        });

        return group;
    }

    private static IResult ServePage(HttpContext context) {
        context.Response.Headers["Content-Security-Policy"] =
            "default-src 'none'; style-src 'unsafe-inline'; script-src 'unsafe-inline'; connect-src 'self'; img-src 'self' data:; base-uri 'none'; frame-ancestors 'none'";
        return Results.Content(CqrsAdminPage.Html, "text/html; charset=utf-8");
    }

    private static IResult StoreNotRegistered(string store) =>
        Results.Problem(
            statusCode: StatusCodes.Status501NotImplemented,
            title: $"The {store} admin store is not registered.");

    private static CqrsAdminSummary Project(AdminMessageSummary summary) => new(
        summary.Key,
        summary.Store,
        summary.MessageType,
        summary.TenantId,
        summary.Status,
        summary.TimestampUtc,
        summary.Attempts,
        summary.ErrorType,
        summary.ErrorMessage);

    private static CqrsAdminDetailsView Project(AdminMessageDetails details, bool includePayload, CqrsAdminOptions options) => new(
        Project(details.Summary),
        includePayload && options.AllowPayloadInspection ? details.Payload : null,
        AdminHeaderRedaction.Redact(details.Headers));

    private static bool TryBuildFilter(HttpContext context, CqrsAdminOptions options, out AdminMessageFilter filter, out IResult? error) {
        filter = new AdminMessageFilter();
        error = null;

        var query = context.Request.Query;
        if(!TryParseInt(query["limit"], options.DefaultLimit, "limit", out var limit, out error)
            || !TryParseInt(query["offset"], 0, "offset", out var offset, out error)
            || !TryParseDate(query["newer-than"], "newer-than", out var newerThan, out error)
            || !TryParseDate(query["older-than"], "older-than", out var olderThan, out error)) {
            return false;
        }

        filter = new AdminMessageFilter {
            TenantId = NullIfWhiteSpace(query["tenant"]),
            MessageType = NullIfWhiteSpace(query["type"]),
            Status = NullIfWhiteSpace(query["status"]),
            CorrelationId = NullIfWhiteSpace(query["correlation"]),
            NewerThanUtc = newerThan,
            OlderThanUtc = olderThan,
            Limit = Math.Clamp(limit, 1, options.MaxLimit),
            Offset = Math.Max(offset, 0),
        };

        return true;
    }

    private static bool TryParseInt(string? raw, int fallback, string name, out int value, out IResult? error) {
        value = fallback;
        error = null;

        if(string.IsNullOrWhiteSpace(raw)) {
            return true;
        }

        if(!int.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out value)) {
            error = InvalidFilter(name, "an integer");
            return false;
        }

        return true;
    }

    private static bool TryParseDate(string? raw, string name, out DateTimeOffset? value, out IResult? error) {
        value = null;
        error = null;

        if(string.IsNullOrWhiteSpace(raw)) {
            return true;
        }

        if(!DateTimeOffset.TryParse(
            raw,
            CultureInfo.InvariantCulture,
            DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal,
            out var parsed)) {
            error = InvalidFilter(name, "an ISO-8601 timestamp");
            return false;
        }

        value = parsed;
        return true;
    }

    private static IResult InvalidFilter(string name, string expected) =>
        Results.Problem(
            statusCode: StatusCodes.Status400BadRequest,
            title: $"The '{name}' filter is invalid.",
            detail: $"Use {expected}.");

    private static string? NullIfWhiteSpace(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value;

    private static string NormalizePrefix(string pathPrefix) {
        ArgumentException.ThrowIfNullOrWhiteSpace(pathPrefix);

        if(!pathPrefix.StartsWith('/')) {
            throw new ArgumentException("CqrsAdminOptions.PathPrefix must start with '/'.", nameof(pathPrefix));
        }

        var prefix = pathPrefix.TrimEnd('/');
        if(prefix.Length == 0) {
            throw new ArgumentException("CqrsAdminOptions.PathPrefix must not be the root path.", nameof(pathPrefix));
        }

        return prefix;
    }

    private static void Validate(CqrsAdminOptions options) {
        if(options.DefaultLimit < 1) {
            throw new ArgumentOutOfRangeException(
                nameof(options),
                options.DefaultLimit,
                "CqrsAdminOptions.DefaultLimit must be at least 1.");
        }

        if(options.MaxLimit < options.DefaultLimit) {
            throw new ArgumentOutOfRangeException(
                nameof(options),
                options.MaxLimit,
                "CqrsAdminOptions.MaxLimit must be greater than or equal to DefaultLimit.");
        }
    }
}

internal sealed record CqrsAdminSnapshot(
    IReadOnlyList<CqrsAdminSummary> Outbox,
    IReadOnlyList<CqrsAdminSummary> DeadLetters,
    IReadOnlyList<CqrsAdminSummary> Deferred,
    IReadOnlyList<CqrsAdminSummary> Sagas,
    CqrsAdminFilterView Filters);

internal sealed record CqrsAdminFilterView(
    string? TenantId,
    string? MessageType,
    string? Status,
    string? CorrelationId,
    DateTimeOffset? NewerThanUtc,
    DateTimeOffset? OlderThanUtc,
    int Limit,
    int Offset);

internal sealed record CqrsAdminSummary(
    string Key,
    string Store,
    string MessageType,
    string? TenantId,
    string Status,
    DateTimeOffset? TimestampUtc,
    int Attempts,
    string? ErrorType,
    string? ErrorMessage);

internal sealed record CqrsAdminDetailsView(
    CqrsAdminSummary Summary,
    string? Payload,
    IReadOnlyDictionary<string, string> Headers);

internal static class CqrsAdminPage {
    internal const string Html = """
        <!doctype html>
        <html lang="en">
        <head>
          <meta charset="utf-8" />
          <meta name="viewport" content="width=device-width, initial-scale=1" />
          <title>Jeninnet CQRS Admin</title>
          <style>
            body { font-family: system-ui, sans-serif; margin: 2rem; color: #222; }
            h1 { margin-bottom: .25rem; }
            .muted { color: #666; }
            section { margin-top: 1.5rem; }
            table { border-collapse: collapse; width: 100%; }
            th, td { border-bottom: 1px solid #ddd; padding: .35rem; text-align: left; vertical-align: top; }
            input, select { padding: .35rem; margin-right: .4rem; }
            button { padding: .35rem .7rem; }
          </style>
        </head>
        <body>
          <h1>Jeninnet CQRS Admin</h1>
          <p class="muted">Read-only. Loopback by default. Payloads stay hidden unless payload inspection is enabled.</p>
          <div>
            <input id="tenant" placeholder="tenant" />
            <input id="type" placeholder="message type" />
            <input id="status" placeholder="status" />
            <input id="correlation" placeholder="correlation" />
            <input id="limit" value="50" size="4" />
            <button onclick="refresh()">Refresh</button>
          </div>
          <section><h2>Outbox</h2><table><thead><tr><th>Key</th><th>Type</th><th>Status</th><th>Tenant</th><th>Attempts</th><th>Timestamp</th></tr></thead><tbody id="outbox"></tbody></table></section>
          <section><h2>Dead letters</h2><table><thead><tr><th>Key</th><th>Type</th><th>Status</th><th>Attempts</th><th>Error</th></tr></thead><tbody id="deadLetters"></tbody></table></section>
          <section><h2>Deferred</h2><table><thead><tr><th>Key</th><th>Type</th><th>Status</th><th>Tenant</th><th>Timestamp</th></tr></thead><tbody id="deferred"></tbody></table></section>
          <section><h2>Sagas</h2><table><thead><tr><th>Key</th><th>Type</th><th>Status</th><th>Tenant</th><th>Timestamp</th></tr></thead><tbody id="sagas"></tbody></table></section>
          <script>
            function esc(value) {
              return String(value ?? '').replace(/[&<>"']/g, c => ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;' }[c]));
            }
            function row(values) {
              return '<tr>' + values.map(value => '<td>' + esc(value) + '</td>').join('') + '</tr>';
            }
            function fill(id, rows, project) {
              document.getElementById(id).innerHTML = rows.map(item => row(project(item))).join('');
            }
            async function refresh() {
              const params = new URLSearchParams();
              for (const id of ['tenant', 'type', 'status', 'correlation', 'limit']) {
                const value = document.getElementById(id).value;
                if (value) params.set(id, value);
              }
              const response = await fetch(base() + 'api/snapshot?' + params.toString());
              if (!response.ok) return;
              const data = await response.json();
              fill('outbox', data.outbox, x => [x.key, x.messageType, x.status, x.tenantId, x.attempts, x.timestampUtc]);
              fill('deadLetters', data.deadLetters, x => [x.key, x.messageType, x.status, x.attempts, x.errorMessage]);
              fill('deferred', data.deferred, x => [x.key, x.messageType, x.status, x.tenantId, x.timestampUtc]);
              fill('sagas', data.sagas, x => [x.key, x.messageType, x.status, x.tenantId, x.timestampUtc]);
            }
            function base() {
              return location.pathname.endsWith('/') ? location.pathname : location.pathname + '/';
            }
            refresh();
            setInterval(refresh, 5000);
          </script>
        </body>
        </html>
        """;
}
