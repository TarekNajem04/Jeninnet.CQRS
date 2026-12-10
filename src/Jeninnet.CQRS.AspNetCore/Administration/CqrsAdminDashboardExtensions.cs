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

        if(!string.IsNullOrWhiteSpace(options.AuthorizationPolicy)) {
            group.RequireAuthorization(options.AuthorizationPolicy);
        }

        if(options.RequiredRoles.Length > 0) {
            group.RequireAuthorization(policy => policy.RequireRole(options.RequiredRoles));
        }

        group.AddEndpointFilter(async (context, next) => {
            var httpContext = context.HttpContext;
            httpContext.Response.Headers.CacheControl = "no-store";
            httpContext.Response.Headers.XContentTypeOptions = "nosniff";

            var remote = httpContext.Connection.RemoteIpAddress;
            var loopback = IsLoopbackHost(httpContext.Request.Host) &&
                           (remote is null || IPAddress.IsLoopback(remote));

            if(!options.AllowRemote && !loopback) {
                return Results.Problem(
                    detail: "Enable CqrsAdminOptions.AllowRemote only behind an authenticated proxy and an explicit authorization policy or role.",
                    statusCode: StatusCodes.Status403Forbidden,
                    title: "The CQRS admin dashboard is loopback-only.");
            }

            // Defense in depth for a host that mapped the dashboard without
            // UseAuthorization: never reach a store as an anonymous remote caller.
            if(HasAuthorization(options) && httpContext.User.Identity?.IsAuthenticated != true) {
                return Results.Unauthorized();
            }

            if(options.RequiredRoles.Length > 0 && !options.RequiredRoles.Any(httpContext.User.IsInRole)) {
                return Results.Forbid();
            }

            return await next(context).ConfigureAwait(false);
        });

        group.MapGet("/", (HttpContext context) => ServePage(context, options));

        MapSnapshotEndpoint(group, options);
        MapDetailEndpoints(group, options);
        MapSagaEndpoints(group, options);
        MapReplayEndpoint(group, options);

        return group;
    }

    private static void MapSnapshotEndpoint(RouteGroupBuilder group, CqrsAdminOptions options) {
        // Cast to the generic delegate: a single-HttpContext lambda returning Task<IResult> is
        // otherwise convertible to RequestDelegate (Task), which skips IResult execution.
        group.MapGet("/api/snapshot", (Func<HttpContext, Task<IResult>>)(context => BuildSnapshotAsync(context, options)));
    }

    private static async Task<IResult> BuildSnapshotAsync(HttpContext context, CqrsAdminOptions options) {
        if(!TryBuildFilter(context, options, out var filter, out var error)) {
            return error!;
        }

        var services = context.RequestServices;
        var cancellationToken = context.RequestAborted;

        var outbox = services.GetService<IOutboxAdminStore>();
        var deadLetters = services.GetService<IDeadLetterAdminStore>();
        var deferred = services.GetService<IDeferredAdminStore>();
        var inbox = services.GetService<IInboxAdminStore>();
        var scheduler = services.GetService<ISchedulerAdminStore>();
        var jobs = services.GetService<IJobAdminStore>();
        var sagas = services.GetService<ISagaAdminStore>();

        var outboxRows = await ListRowsAsync(outbox, filter, static (store, value, token) => store.ListAsync(value, token), cancellationToken).ConfigureAwait(false);
        var deadLetterRows = await ListRowsAsync(deadLetters, filter, static (store, value, token) => store.ListAsync(value, token), cancellationToken).ConfigureAwait(false);
        var deferredRows = await ListRowsAsync(deferred, filter, static (store, value, token) => store.ListAsync(value, token), cancellationToken).ConfigureAwait(false);
        var inboxRows = await ListRowsAsync(inbox, filter, static (store, value, token) => store.ListAsync(value, token), cancellationToken).ConfigureAwait(false);
        var schedulerRows = await ListRowsAsync(scheduler, filter, static (store, value, token) => store.ListAsync(value, token), cancellationToken).ConfigureAwait(false);
        var jobRows = await ListRowsAsync(jobs, filter, static (store, value, token) => store.ListAsync(value, token), cancellationToken).ConfigureAwait(false);

        var stuckOnly = IsTrue(context.Request.Query["stuck"]);
        var sagaFilter = stuckOnly ? filter with { Limit = 1000, Offset = 0 } : filter;
        var sagaRows = await ListRowsAsync(sagas, sagaFilter, static (store, value, token) => store.ListAsync(value, token), cancellationToken).ConfigureAwait(false);

        if(stuckOnly) {
            var now = (services.GetService<TimeProvider>() ?? TimeProvider.System).GetUtcNow();
            var sagaCatalog = services.GetService<ISagaAdminCatalog>();
            sagaRows = sagaRows
                .Where(row => !IsTerminal(sagaCatalog, row) && IsStuck(row, now, options.SagaStuckAfter))
                .Take(filter.Limit)
                .ToList();
        }

        return Results.Json(new CqrsAdminSnapshot(
            outboxRows,
            deadLetterRows,
            deferredRows,
            inboxRows,
            schedulerRows,
            jobRows,
            sagaRows,
            [
                new CqrsAdminStoreStatus("outbox", outbox is not null, outboxRows.Count),
                new CqrsAdminStoreStatus("dead-letter", deadLetters is not null, deadLetterRows.Count),
                new CqrsAdminStoreStatus("deferred", deferred is not null, deferredRows.Count),
                new CqrsAdminStoreStatus("inbox", inbox is not null, inboxRows.Count),
                new CqrsAdminStoreStatus("scheduler", scheduler is not null, schedulerRows.Count),
                new CqrsAdminStoreStatus("jobs", jobs is not null, jobRows.Count),
                new CqrsAdminStoreStatus("saga", sagas is not null, sagaRows.Count),
            ],
            options.EnableSagaActions,
            new CqrsAdminFilterView(
                filter.TenantId,
                filter.MessageType,
                filter.Status,
                filter.CorrelationId,
                filter.NewerThanUtc,
                filter.OlderThanUtc,
                filter.Limit,
                filter.Offset)));
    }

    private static async Task<List<CqrsAdminSummary>> ListRowsAsync<TStore>(
        TStore? store,
        AdminMessageFilter filter,
        Func<TStore, AdminMessageFilter, CancellationToken, Task<IReadOnlyList<AdminMessageSummary>>> list,
        CancellationToken cancellationToken)
        where TStore : class {
        if(store is null) {
            return [];
        }

        var rows = await list(store, filter, cancellationToken).ConfigureAwait(false);

        return [.. rows.Select(Project)];
    }

    private static void MapDetailEndpoints(RouteGroupBuilder group, CqrsAdminOptions options) {
        group.MapGet("/api/outbox/{**key}", (HttpContext context, string key, bool includePayload = false) =>
            GetOutboxDetailsAsync(context, key, includePayload, options));
        group.MapGet("/api/dead-letters/{**key}", (HttpContext context, string key, bool includePayload = false) =>
            GetDeadLetterDetailsAsync(context, key, includePayload, options));
        group.MapGet("/api/deferred/{**key}", (HttpContext context, string key, bool includePayload = false) =>
            GetDeferredDetailsAsync(context, key, includePayload, options));
        group.MapGet("/api/inbox/{**id}", (HttpContext context, string id, string? tenant = null, bool includePayload = false) =>
            GetInboxDetailsAsync(context, id, tenant, includePayload, options));
        group.MapGet("/api/scheduler/{**key}", (HttpContext context, string key, string? tenant = null, bool includePayload = false) =>
            GetSchedulerDetailsAsync(context, key, tenant, includePayload, options));
        group.MapGet("/api/jobs/{**id}", (HttpContext context, string id, bool includePayload = false) =>
            GetJobDetailsAsync(context, id, includePayload, options));
        group.MapGet("/api/sagas/{stateType}/{**id}", (HttpContext context, string stateType, string id, bool includePayload = false) =>
            GetSagaDetailsAsync(context, stateType, id, includePayload, options));
    }

    private static async Task<IResult> GetOutboxDetailsAsync(HttpContext context, string key, bool includePayload, CqrsAdminOptions options) {
        var store = context.RequestServices.GetService<IOutboxAdminStore>();
        return store is null
            ? StoreNotRegistered("outbox")
            : await GetDetailsAsync(store.GetAsync(key, context.RequestAborted), includePayload, options).ConfigureAwait(false);
    }

    private static async Task<IResult> GetDeadLetterDetailsAsync(HttpContext context, string key, bool includePayload, CqrsAdminOptions options) {
        var store = context.RequestServices.GetService<IDeadLetterAdminStore>();
        return store is null
            ? StoreNotRegistered("dead-letter")
            : await GetDetailsAsync(store.GetAsync(key, context.RequestAborted), includePayload, options).ConfigureAwait(false);
    }

    private static async Task<IResult> GetDeferredDetailsAsync(HttpContext context, string key, bool includePayload, CqrsAdminOptions options) {
        var store = context.RequestServices.GetService<IDeferredAdminStore>();
        return store is null
            ? StoreNotRegistered("deferred")
            : await GetDetailsAsync(store.GetAsync(key, context.RequestAborted), includePayload, options).ConfigureAwait(false);
    }

    private static async Task<IResult> GetInboxDetailsAsync(HttpContext context, string id, string? tenant, bool includePayload, CqrsAdminOptions options) {
        var store = context.RequestServices.GetService<IInboxAdminStore>();
        return store is null
            ? StoreNotRegistered("inbox")
            : await GetDetailsAsync(store.GetAsync(id, tenant, context.RequestAborted), includePayload, options).ConfigureAwait(false);
    }

    private static async Task<IResult> GetSchedulerDetailsAsync(HttpContext context, string key, string? tenant, bool includePayload, CqrsAdminOptions options) {
        var store = context.RequestServices.GetService<ISchedulerAdminStore>();
        return store is null
            ? StoreNotRegistered("scheduler")
            : await GetDetailsAsync(store.GetAsync(key, tenant, context.RequestAborted), includePayload, options).ConfigureAwait(false);
    }

    private static async Task<IResult> GetJobDetailsAsync(HttpContext context, string id, bool includePayload, CqrsAdminOptions options) {
        var store = context.RequestServices.GetService<IJobAdminStore>();
        return store is null
            ? StoreNotRegistered("jobs")
            : await GetDetailsAsync(store.GetAsync(id, context.RequestAborted), includePayload, options).ConfigureAwait(false);
    }

    private static async Task<IResult> GetSagaDetailsAsync(HttpContext context, string stateType, string id, bool includePayload, CqrsAdminOptions options) {
        var store = context.RequestServices.GetService<ISagaAdminStore>();
        if(store is null) {
            return StoreNotRegistered("saga");
        }

        var canonical = context.RequestServices.GetService<ISagaAdminCatalog>()?.ResolveStateType(stateType) ?? stateType;
        return await GetDetailsAsync(store.GetAsync(canonical, id, context.RequestAborted), includePayload, options).ConfigureAwait(false);
    }

    private static async Task<IResult> GetDetailsAsync(Task<AdminMessageDetails?> pending, bool includePayload, CqrsAdminOptions options) {
        var details = await pending.ConfigureAwait(false);
        return details is null
            ? Results.NotFound()
            : Results.Json(Project(details, includePayload, options));
    }

    private static void MapSagaEndpoints(RouteGroupBuilder group, CqrsAdminOptions options) {
        group.MapGet("/api/sagas/timeline/{stateType}/{**id}", (HttpContext context, string stateType, string id, int? limit = null) =>
            BuildTimelineAsync(context, stateType, id, limit, options));
        group.MapGet("/api/sagas/{stateType}/{sagaId}/actions", (HttpContext context, string stateType, string sagaId) =>
            GetSagaActionsAsync(context, stateType, sagaId, options));
        group.MapPost("/api/sagas/{stateType}/{sagaId}/actions/{action}", (HttpContext context, string stateType, string sagaId, string action) =>
            RunSagaActionAsync(context, stateType, sagaId, action, options));
    }

    private static async Task<IResult> BuildTimelineAsync(HttpContext context, string stateType, string id, int? limit, CqrsAdminOptions options) {
        var timelineStore = context.RequestServices.GetService<ISagaTimelineStore>();
        if(timelineStore is null) {
            return StoreNotRegistered("saga timeline");
        }

        var catalog = context.RequestServices.GetService<ISagaAdminCatalog>();
        var canonical = catalog?.ResolveStateType(stateType) ?? stateType;
        var sagaStore = context.RequestServices.GetService<ISagaAdminStore>();
        AdminMessageDetails? details = null;
        if(sagaStore is not null) {
            details = await sagaStore.GetAsync(canonical, id, context.RequestAborted).ConfigureAwait(false);
            if(details is null) {
                return Results.NotFound();
            }
        }

        var entries = await timelineStore.ListAsync(
            canonical,
            id,
            Math.Clamp(limit ?? options.TimelineLimit, 1, 1000),
            context.RequestAborted).ConfigureAwait(false);

        var last = entries.Count == 0 ? null : entries[entries.Count - 1];
        var now = (context.RequestServices.GetService<TimeProvider>() ?? TimeProvider.System).GetUtcNow();
        var state = details?.Summary.Status ?? last?.ToState ?? string.Empty;
        var terminal = catalog?.IsTerminal(canonical, state) ?? false;
        var updated = details?.Summary.TimestampUtc ?? last?.TimestampUtc;
        var stuck = !terminal && updated is { } timestamp && now - timestamp >= options.SagaStuckAfter;

        var deadLetterStore = context.RequestServices.GetService<IDeadLetterAdminStore>();
        IReadOnlyList<CqrsAdminDeadLetterLink> deadLetters = deadLetterStore is null
            ? []
            : (await deadLetterStore.ListAsync(
                    new AdminMessageFilter { CorrelationId = id, Limit = 20 },
                    context.RequestAborted).ConfigureAwait(false))
                .Select(row => new CqrsAdminDeadLetterLink(
                    row.Key,
                    row.MessageType,
                    row.Status,
                    row.Attempts,
                    row.ErrorMessage,
                    BuildDeadLetterUrl(options, row.Key)))
                .ToList();

        return Results.Json(new CqrsAdminSagaTimeline(
            details is null ? null : Project(details.Summary),
            canonical,
            entries.Select(ProjectTimeline).ToList(),
            deadLetters,
            terminal,
            stuck,
            options.SagaStuckAfter.TotalSeconds));
    }

    private static async Task<IResult> GetSagaActionsAsync(HttpContext context, string stateType, string sagaId, CqrsAdminOptions options) {
        if(!options.EnableSagaActions) {
            return SagaActionsDisabled();
        }

        var store = context.RequestServices.GetService<ISagaAdminStore>();
        if(store is null) {
            return StoreNotRegistered("saga");
        }

        var catalog = context.RequestServices.GetService<ISagaAdminCatalog>();
        var canonical = catalog?.ResolveStateType(stateType) ?? stateType;
        var details = await store.GetAsync(canonical, sagaId, context.RequestAborted).ConfigureAwait(false);
        if(details is null) {
            return Results.NotFound();
        }

        var actions = catalog?.GetActions(canonical) ?? [];
        var terminal = catalog?.IsTerminal(canonical, details.Summary.Status) ?? false;

        return Results.Json(new CqrsAdminSagaActions(
            sagaId,
            canonical,
            details.Summary.Status,
            terminal,
            actions.Select(ProjectAction).ToList()));
    }

    private static async Task<IResult> RunSagaActionAsync(HttpContext context, string stateType, string sagaId, string action, CqrsAdminOptions options) {
        if(!options.EnableSagaActions) {
            return SagaActionsDisabled();
        }

        var antiforgeryError = await ValidateAntiforgeryAsync(context, options).ConfigureAwait(false);
        if(antiforgeryError is not null) {
            return antiforgeryError;
        }

        var store = context.RequestServices.GetService<ISagaAdminStore>();
        if(store is null) {
            return StoreNotRegistered("saga");
        }

        var actor = context.User.Identity?.Name;
        var result = await store.ExecuteActionAsync(
            string.IsNullOrWhiteSpace(actor) ? DefaultActor : actor,
            stateType,
            sagaId,
            action,
            context.RequestAborted).ConfigureAwait(false);

        return Results.Json(result);
    }

    private static void MapReplayEndpoint(RouteGroupBuilder group, CqrsAdminOptions options) {
        group.MapPost("/api/dead-letters/replay", async (HttpContext context, string? key = null) => {
            if(string.IsNullOrWhiteSpace(key)) {
                return Results.Problem(
                    statusCode: StatusCodes.Status400BadRequest,
                    title: "The 'key' query parameter is required.");
            }

            var antiforgeryError = await ValidateAntiforgeryAsync(context, options).ConfigureAwait(false);
            if(antiforgeryError is not null) {
                return antiforgeryError;
            }

            if(!options.EnableDeadLetterReplay) {
                return Results.Problem(
                    detail: "Set CqrsAdminOptions.EnableDeadLetterReplay only after confirming the handler is idempotent.",
                    statusCode: StatusCodes.Status403Forbidden,
                    title: "Dead-letter replay is disabled.");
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
    }

    private static async Task<IResult?> ValidateAntiforgeryAsync(HttpContext context, CqrsAdminOptions options) {
        if(!options.RequireAntiforgeryToken) {
            return null;
        }

        var antiforgery = context.RequestServices.GetService<IAntiforgery>();
        if(antiforgery is null) {
            return Results.Problem(
                detail: "Call AddAntiforgery() when CqrsAdminOptions.RequireAntiforgeryToken is enabled.",
                statusCode: StatusCodes.Status500InternalServerError,
                title: "Antiforgery validation is not configured.");
        }

        try {
            await antiforgery.ValidateRequestAsync(context).ConfigureAwait(false);
            return null;
        }
        catch(AntiforgeryValidationException) {
            return Results.Problem(
                statusCode: StatusCodes.Status400BadRequest,
                title: "The antiforgery token is missing or invalid.");
        }
    }

    private static bool IsLoopbackHost(HostString host) {
        if(!host.HasValue) {
            return false;
        }

        var value = host.Host;
        if(string.Equals(value, "localhost", StringComparison.OrdinalIgnoreCase)) {
            return true;
        }

        return IPAddress.TryParse(value.Trim('[', ']'), out var address) && IPAddress.IsLoopback(address);
    }

    private static bool HasAuthorization(CqrsAdminOptions options) =>
        !string.IsNullOrWhiteSpace(options.AuthorizationPolicy) || options.RequiredRoles is { Length: > 0 };

    private static IResult ServePage(HttpContext context, CqrsAdminOptions options) {
        // The page has one inline style and one inline script. A per-response nonce keeps the CSP
        // restrictive without 'unsafe-inline'; every inline handler is delegated from the script.
        var nonce = Convert.ToBase64String(RandomNumberGenerator.GetBytes(16));
        context.Response.Headers.ContentSecurityPolicy =
            $"default-src 'none'; style-src 'nonce-{nonce}'; script-src 'nonce-{nonce}'; connect-src 'self'; img-src 'self' data:; base-uri 'none'; frame-ancestors 'none'";

        var token = options.RequireAntiforgeryToken
            ? context.RequestServices.GetService<IAntiforgery>()?.GetAndStoreTokens(context).RequestToken
            : null;
        var html = CqrsAdminPage.Html
            .Replace("__CQRS_REQUIRE_ANTIFORGERY__", options.RequireAntiforgeryToken ? "true" : "false", StringComparison.Ordinal)
            .Replace("__CQRS_ANTIFORGERY_TOKEN__", token ?? string.Empty, StringComparison.Ordinal)
            .Replace("__CQRS_NONCE__", nonce, StringComparison.Ordinal);

        return Results.Content(html, "text/html; charset=utf-8");
    }

    private static CqrsAdminSagaAction ProjectAction(SagaOperationalActionInfo action) =>
        new(action.Name, action.Kind.ToString(), action.TargetState, action.AllowedState, action.Description);

    private static IResult StoreNotRegistered(string store) =>
        Results.Problem(
            statusCode: StatusCodes.Status501NotImplemented,
            title: $"The {store} admin store is not registered.");

    private static IResult SagaActionsDisabled() =>
        Results.Problem(
            detail: "Set CqrsAdminOptions.EnableSagaActions only after the saga machines declare the operations they support.",
            statusCode: StatusCodes.Status403Forbidden,
            title: "Saga operational actions are disabled.");

    private static bool IsTrue(string? value) =>
        string.Equals(value, "true", StringComparison.OrdinalIgnoreCase) ||
        string.Equals(value, "1", StringComparison.Ordinal);

    private static bool IsTerminal(ISagaAdminCatalog? catalog, CqrsAdminSummary summary) =>
        catalog?.IsTerminal(summary.MessageType, summary.Status) ?? false;

    private static bool IsStuck(CqrsAdminSummary summary, DateTimeOffset now, TimeSpan threshold) =>
        summary.TimestampUtc is { } timestamp && now - timestamp >= threshold;

    private static string BuildDeadLetterUrl(CqrsAdminOptions options, string key) =>
        $"{NormalizePrefix(options.PathPrefix)}/api/dead-letters/{Uri.EscapeDataString(key)}";

    private static CqrsAdminTimelineEntry ProjectTimeline(SagaTimelineEntry entry) => new(
        entry.TimestampUtc,
        entry.Kind.ToString(),
        entry.FromState,
        entry.ToState,
        entry.MessageType,
        entry.Status,
        entry.Version,
        entry.IsTimeout,
        entry.StepId,
        entry.ErrorType,
        entry.ErrorMessage);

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
            detail: $"Use {expected}.",
            statusCode: StatusCodes.Status400BadRequest,
            title: $"The '{name}' filter is invalid.");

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

        if(options.SagaStuckAfter < TimeSpan.Zero) {
            throw new ArgumentOutOfRangeException(
                nameof(options),
                options.SagaStuckAfter,
                "CqrsAdminOptions.SagaStuckAfter must not be negative.");
        }

        if(options.TimelineLimit < 1) {
            throw new ArgumentOutOfRangeException(
                nameof(options),
                options.TimelineLimit,
                "CqrsAdminOptions.TimelineLimit must be at least 1.");
        }

        if(options.RequiredRoles?.Any(string.IsNullOrWhiteSpace) != false) {
            throw new ArgumentException("CqrsAdminOptions.RequiredRoles must not contain empty role names.", nameof(options));
        }

        if(options.AllowRemote && !HasAuthorization(options)) {
            throw new InvalidOperationException(
                "CqrsAdminOptions.AllowRemote requires AuthorizationPolicy or RequiredRoles. Keep remote access behind an authenticated proxy and an explicit authorization requirement.");
        }
    }
}

internal sealed record CqrsAdminSnapshot(
    IReadOnlyList<CqrsAdminSummary> Outbox,
    IReadOnlyList<CqrsAdminSummary> DeadLetters,
    IReadOnlyList<CqrsAdminSummary> Deferred,
    IReadOnlyList<CqrsAdminSummary> Inbox,
    IReadOnlyList<CqrsAdminSummary> Scheduler,
    IReadOnlyList<CqrsAdminSummary> Jobs,
    IReadOnlyList<CqrsAdminSummary> Sagas,
    IReadOnlyList<CqrsAdminStoreStatus> Stores,
    bool SagaActionsEnabled,
    CqrsAdminFilterView Filters);

internal sealed record CqrsAdminStoreStatus(
    string Store,
    bool Registered,
    int Rows);

internal sealed record CqrsAdminSagaActions(
    string SagaId,
    string StateType,
    string State,
    bool IsTerminal,
    IReadOnlyList<CqrsAdminSagaAction> Actions);

internal sealed record CqrsAdminSagaAction(
    string Name,
    string Kind,
    string? TargetState,
    string? AllowedState,
    string? Description);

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

internal sealed record CqrsAdminSagaTimeline(
    CqrsAdminSummary? Saga,
    string StateType,
    IReadOnlyList<CqrsAdminTimelineEntry> Entries,
    IReadOnlyList<CqrsAdminDeadLetterLink> DeadLetters,
    bool IsTerminal,
    bool IsStuck,
    double StuckAfterSeconds);

internal sealed record CqrsAdminTimelineEntry(
    DateTimeOffset TimestampUtc,
    string Kind,
    string? FromState,
    string? ToState,
    string? MessageType,
    string? Status,
    long? Version,
    bool IsTimeout,
    string? StepId,
    string? ErrorType,
    string? ErrorMessage);

internal sealed record CqrsAdminDeadLetterLink(
    string Key,
    string MessageType,
    string Status,
    int Attempts,
    string? ErrorMessage,
    string DetailUrl);

internal static class CqrsAdminPage {
    internal const string Html = """
        <!doctype html>
        <html lang="en">
        <head>
          <meta charset="utf-8" />
          <meta name="viewport" content="width=device-width, initial-scale=1" />
          <meta name="cqrs-antiforgery" content="__CQRS_ANTIFORGERY_TOKEN__" />
          <title>Jeninnet CQRS Admin</title>
          <style nonce="__CQRS_NONCE__">
            body { font-family: system-ui, sans-serif; margin: 2rem; color: #222; }
            h1 { margin-bottom: .25rem; }
            .muted { color: #666; }
            section { margin-top: 1.5rem; }
            table { border-collapse: collapse; width: 100%; }
            th, td { border-bottom: 1px solid #ddd; padding: .35rem; text-align: left; vertical-align: top; }
            input, select { padding: .35rem; margin-right: .4rem; }
            label { margin-right: .6rem; }
            button { padding: .35rem .7rem; }
            a { color: #055; }
            .badge { display: inline-block; padding: .1rem .35rem; border-radius: .25rem; background: #eee; font-size: .85em; }
            .badge.timeout { background: #fff3cd; }
            .badge.fault { background: #f8d7da; }
            .badge.compensation { background: #d1ecf1; }
            #timelinePanel { border-top: 2px solid #ddd; padding-top: 1rem; }
            #actionsPanel { border-top: 2px solid #ddd; padding-top: 1rem; }
            #actions button { margin: 0 .5rem .5rem 0; }
          </style>
        </head>
        <body data-antiforgery="__CQRS_REQUIRE_ANTIFORGERY__">
          <h1>Jeninnet CQRS Admin</h1>
          <p class="muted">Read-only. Loopback by default. Payloads stay hidden unless payload inspection is enabled.</p>
          <div>
            <input id="tenant" placeholder="tenant" />
            <input id="type" placeholder="message type" />
            <input id="status" placeholder="status" />
            <input id="correlation" placeholder="correlation" />
            <input id="limit" value="50" size="4" />
            <input id="stuck" type="checkbox" /><label for="stuck">Stuck only</label>
            <button type="button" data-cqrs-action="refresh">Refresh</button>
          </div>
          <section><h2>Store status</h2><table><thead><tr><th>Store</th><th>Registered</th><th>Rows (filtered)</th></tr></thead><tbody id="stores"></tbody></table></section>
          <section><h2>Outbox</h2><table><thead><tr><th>Key</th><th>Type</th><th>Status</th><th>Tenant</th><th>Attempts</th><th>Timestamp</th></tr></thead><tbody id="outbox"></tbody></table></section>
          <section><h2>Dead letters</h2><table><thead><tr><th>Key</th><th>Type</th><th>Status</th><th>Attempts</th><th>Error</th></tr></thead><tbody id="deadLetters"></tbody></table></section>
          <section><h2>Deferred</h2><table><thead><tr><th>Key</th><th>Type</th><th>Status</th><th>Tenant</th><th>Timestamp</th></tr></thead><tbody id="deferred"></tbody></table></section>
          <section><h2>Inbox</h2><table><thead><tr><th>Key</th><th>Status</th><th>Tenant</th><th>Timestamp</th></tr></thead><tbody id="inbox"></tbody></table></section>
          <section><h2>Scheduler</h2><table><thead><tr><th>Key</th><th>Type</th><th>Status</th><th>Tenant</th><th>Attempts</th><th>Next run</th></tr></thead><tbody id="scheduler"></tbody></table></section>
          <section><h2>Jobs</h2><table><thead><tr><th>Key</th><th>Type</th><th>Status</th><th>Tenant</th><th>Attempts</th><th>Error</th></tr></thead><tbody id="jobs"></tbody></table></section>
          <section><h2>Sagas</h2><table><thead><tr><th>Key</th><th>Type</th><th>Status</th><th>Tenant</th><th>Timestamp</th><th>Timeline</th><th>Actions</th></tr></thead><tbody id="sagas"></tbody></table></section>
          <section id="actionsPanel" hidden>
            <h2>Actions: <span id="actionsTitle"></span> <button type="button" data-cqrs-close="actionsPanel">Close</button></h2>
            <p class="muted" id="actionsMeta"></p>
            <div id="actions"></div>
          </section>
          <section id="timelinePanel" hidden>
            <h2>Timeline: <span id="timelineTitle"></span> <button type="button" data-cqrs-close="timelinePanel">Close</button></h2>
            <p class="muted" id="timelineMeta"></p>
            <table>
              <thead><tr><th>Time</th><th>Kind</th><th>Message</th><th>From</th><th>To</th><th>Version</th><th>Detail</th></tr></thead>
              <tbody id="timeline"></tbody>
            </table>
            <h3>Linked dead letters</h3>
            <ul id="timelineDeadLetters"></ul>
          </section>
          <script nonce="__CQRS_NONCE__">
            function esc(value) {
              return String(value ?? '').replace(/[&<>"']/g, c => ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;' }[c]));
            }
            function row(values) {
              return '<tr>' + values.map(value => '<td>' + esc(value) + '</td>').join('') + '</tr>';
            }
            let sagaActionsEnabled = false;
            function antiforgeryHeaders() {
              if (document.body.dataset.antiforgery !== 'true') return {};
              const token = document.querySelector('meta[name="cqrs-antiforgery"]').content;
              return token ? { 'RequestVerificationToken': token } : {};
            }
            function fill(id, rows, project) {
              document.getElementById(id).innerHTML = rows.map(item => row(project(item))).join('');
            }
            function sagaRow(item) {
              const actions = sagaActionsEnabled
                ? '<td><button type="button" data-cqrs-show-actions data-type="' + esc(item.messageType) + '" data-id="' + esc(item.key) + '">Actions</button></td>'
                : '<td></td>';
              return '<tr>' +
                '<td>' + esc(item.key) + '</td>' +
                '<td>' + esc(item.messageType) + '</td>' +
                '<td>' + esc(item.status) + '</td>' +
                '<td>' + esc(item.tenantId) + '</td>' +
                '<td>' + esc(item.timestampUtc) + '</td>' +
                '<td><button type="button" data-cqrs-show-timeline data-type="' + esc(item.messageType) + '" data-id="' + esc(item.key) + '">Timeline</button></td>' +
                actions +
                '</tr>';
            }
            async function showActions(button) {
              const type = button.dataset.type;
              const id = button.dataset.id;
              const panel = document.getElementById('actionsPanel');
              const meta = document.getElementById('actionsMeta');
              const list = document.getElementById('actions');
              panel.hidden = false;
              document.getElementById('actionsTitle').textContent = id;
              meta.textContent = 'Loading...';
              list.innerHTML = '';
              const url = base() + 'api/sagas/' + encodeURIComponent(type) + '/' + encodeURIComponent(id) + '/actions';
              const response = await fetch(url);
              if (response.status === 403) { meta.textContent = 'Saga actions are disabled.'; return; }
              if (response.status === 404) { meta.textContent = 'Saga not found.'; return; }
              if (response.status === 501) { meta.textContent = 'The saga admin store is not registered.'; return; }
              if (!response.ok) { meta.textContent = 'Action request failed.'; return; }
              const data = await response.json();
              meta.textContent = 'state ' + esc(data.state) + (data.isTerminal ? ' · terminal' : '');
              list.innerHTML = data.actions.length
                ? data.actions.map(a => '<button type="button" data-cqrs-run-action data-type="' + esc(data.stateType) + '" data-id="' + esc(data.sagaId) + '" data-action="' + esc(a.name) + '">' + esc(a.name) + ' · ' + esc(a.kind) + (a.targetState ? ' → ' + esc(a.targetState) : '') + '</button>').join('')
                : '<span class="muted">No actions are declared for this saga.</span>';
            }
            async function runAction(button) {
              const meta = document.getElementById('actionsMeta');
              const url = base() + 'api/sagas/' + encodeURIComponent(button.dataset.type) + '/' + encodeURIComponent(button.dataset.id) + '/actions/' + encodeURIComponent(button.dataset.action);
              const response = await fetch(url, { method: 'POST', headers: antiforgeryHeaders() });
              if (!response.ok) {
                meta.textContent = 'Action request failed (' + response.status + ').';
                return;
              }
              const result = await response.json();
              meta.textContent = result.executed ? 'Executed.' : ('Rejected: ' + esc(result.error ?? 'unknown reason'));
              await refresh();
            }
            function kindCell(entry) {
              if (entry.kind === 'Compensation') return '<span class="badge compensation">Compensation</span>';
              if (entry.kind === 'Fault') return '<span class="badge fault">Fault</span>';
              if (entry.isTimeout) return '<span class="badge timeout">Timeout</span>';
              return esc(entry.kind);
            }
            function showTimeline(button) {
              const type = button.dataset.type;
              const id = button.dataset.id;
              const panel = document.getElementById('timelinePanel');
              const meta = document.getElementById('timelineMeta');
              panel.hidden = false;
              document.getElementById('timelineTitle').textContent = id;
              document.getElementById('timeline').innerHTML = '';
              document.getElementById('timelineDeadLetters').innerHTML = '';
              meta.textContent = 'Loading...';
              const url = base() + 'api/sagas/timeline/' + encodeURIComponent(type) + '/' + encodeURIComponent(id);
              fetch(url).then(async response => {
                if (response.status === 404) { meta.textContent = 'Saga not found.'; return; }
                if (response.status === 501) { meta.textContent = 'Timeline history is not registered. Add AddCqrsSagaTimeline().'; return; }
                if (!response.ok) { meta.textContent = 'Timeline request failed.'; return; }
                const data = await response.json();
                const last = data.entries.length ? data.entries[data.entries.length - 1] : null;
                const bits = [];
                if (data.saga) bits.push('state ' + data.saga.status);
                if (last && last.version != null) bits.push('version ' + last.version);
                if (data.isTerminal) bits.push('terminal');
                if (data.isStuck) bits.push('stuck > ' + data.stuckAfterSeconds + 's');
                meta.textContent = bits.join(' · ');
                document.getElementById('timeline').innerHTML = data.entries.map(entry => {
                  const detail = entry.stepId ? 'step ' + entry.stepId : (entry.errorType ? entry.errorType + ': ' + (entry.errorMessage ?? '') : '');
                  return '<tr>' +
                    '<td>' + esc(entry.timestampUtc) + '</td>' +
                    '<td>' + kindCell(entry) + '</td>' +
                    '<td>' + esc(entry.messageType) + '</td>' +
                    '<td>' + esc(entry.fromState) + '</td>' +
                    '<td>' + esc(entry.toState) + '</td>' +
                    '<td>' + esc(entry.version) + '</td>' +
                    '<td>' + esc(detail) + '</td>' +
                    '</tr>';
                }).join('');
                const list = document.getElementById('timelineDeadLetters');
                list.innerHTML = data.deadLetters.length
                  ? data.deadLetters.map(x => '<li><a href="' + esc(x.detailUrl) + '">' + esc(x.key) + '</a> — ' + esc(x.messageType) + ' (' + esc(x.status) + ', attempts ' + esc(x.attempts) + ')' + (x.errorMessage ? ': ' + esc(x.errorMessage) : '') + '</li>').join('')
                  : '<li class="muted">No linked dead letters.</li>';
              });
            }
            async function refresh() {
              const params = new URLSearchParams();
              for (const id of ['tenant', 'type', 'status', 'correlation', 'limit']) {
                const value = document.getElementById(id).value;
                if (value) params.set(id, value);
              }
              if (document.getElementById('stuck').checked) params.set('stuck', 'true');
              const response = await fetch(base() + 'api/snapshot?' + params.toString());
              if (!response.ok) return;
              const data = await response.json();
              fill('stores', data.stores, x => [x.store, x.registered ? 'registered' : 'not registered', x.rows]);
              fill('outbox', data.outbox, x => [x.key, x.messageType, x.status, x.tenantId, x.attempts, x.timestampUtc]);
              fill('deadLetters', data.deadLetters, x => [x.key, x.messageType, x.status, x.attempts, x.errorMessage]);
              fill('deferred', data.deferred, x => [x.key, x.messageType, x.status, x.tenantId, x.timestampUtc]);
              fill('inbox', data.inbox, x => [x.key, x.status, x.tenantId, x.timestampUtc]);
              fill('scheduler', data.scheduler, x => [x.key, x.messageType, x.status, x.tenantId, x.attempts, x.timestampUtc]);
              fill('jobs', data.jobs, x => [x.key, x.messageType, x.status, x.tenantId, x.attempts, x.errorMessage]);
              sagaActionsEnabled = data.sagaActionsEnabled === true;
              document.getElementById('sagas').innerHTML = data.sagas.map(sagaRow).join('');
            }
            function base() {
              return location.pathname.endsWith('/') ? location.pathname : location.pathname + '/';
            }
            document.addEventListener('click', event => {
              const element = event.target;
              const button = element instanceof Element ? element.closest('button') : null;
              if (!button) return;
              if (button.dataset.cqrsAction === 'refresh') { refresh(); return; }
              if (button.dataset.cqrsClose) { document.getElementById(button.dataset.cqrsClose).hidden = true; return; }
              if ('cqrsShowActions' in button.dataset) { showActions(button); return; }
              if ('cqrsShowTimeline' in button.dataset) { showTimeline(button); return; }
              if ('cqrsRunAction' in button.dataset) { runAction(button); }
            });
            refresh();
            setInterval(refresh, 5000);
          </script>
          <p class="muted">
            Guides:
            <a href="https://tareknajem04.github.io/Jeninnet.CQRS/guides/operations.html">operations</a> ·
            <a href="https://tareknajem04.github.io/Jeninnet.CQRS/guides/outbox-inbox.html">outbox and inbox</a> ·
            <a href="https://tareknajem04.github.io/Jeninnet.CQRS/guides/deferred-scheduling.html">scheduler</a> ·
            <a href="https://tareknajem04.github.io/Jeninnet.CQRS/guides/runbooks.html">runbooks</a>
          </p>
        </body>
        </html>
        """;
}
