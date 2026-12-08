//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//

namespace Jeninnet.CQRS.Mcp;

/// <summary>
/// Read-only operations behind the MCP tools and resources. Every call resolves its optional
/// dependencies from a fresh scope, so scoped admin stores are never captured by the singleton.
/// </summary>
public sealed partial class CqrsMcpReadOnlyOperations {
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly IOptions<CqrsMcpOptions> _options;
    private readonly ILogger? _logger;

    /// <summary>Initializes a new instance of the <see cref="CqrsMcpReadOnlyOperations"/> class.</summary>
    /// <param name="scopeFactory">Creates a request scope for optional application services.</param>
    /// <param name="options">The read-only server options.</param>
    /// <param name="loggerFactory">Optional logging factory.</param>
    public CqrsMcpReadOnlyOperations(
        IServiceScopeFactory scopeFactory,
        IOptions<CqrsMcpOptions> options,
        ILoggerFactory? loggerFactory = null) {
        Guard.NotNull(scopeFactory);
        Guard.NotNull(options);

        _scopeFactory = scopeFactory;
        _options = options;
        _logger = loggerFactory?.CreateLogger<CqrsMcpReadOnlyOperations>();
    }

    /// <summary>Returns the handler and route catalog exposed by the application diagnostics.</summary>
    public CqrsMcpCatalog GetCatalog() {
        var limit = CatalogLimit();

        using var scope = _scopeFactory.CreateScope();
        var application = scope.ServiceProvider.GetService<ICqrsApplicationDiagnostics>();

        if(application is not null) {
            try {
                var description = application.Describe();
                var handlers = description.Handlers
                    .Select(static handler => new CqrsMcpHandler(handler.Handler, handler.Message, handler.Result, handler.Kind))
                    .ToArray();
                var routes = description.Routes
                    .Select(static route => new CqrsMcpRoute(route.Message, route.Status, route.Handlers, route.Explanation))
                    .ToArray();

                return new CqrsMcpCatalog(
                    Available: true,
                    HandlerCount: handlers.Length,
                    RouteCount: routes.Length,
                    WarningCount: description.Warnings.Count,
                    Truncated: handlers.Length > limit || routes.Length > limit,
                    Handlers: handlers.Take(limit).ToArray(),
                    Routes: routes.Take(limit).ToArray());
            }
            catch(Exception exception) {
                LogFailure("application diagnostics", exception);
            }
        }

        var registration = scope.ServiceProvider.GetService<ICqrsRegistrationDiagnostics>();

        if(registration is null) {
            return UnavailableCatalog();
        }

        try {
            var handlers = registration.Handlers
                .Select(static handler => new CqrsMcpHandler(
                    handler.HandlerType,
                    handler.MessageType,
                    Result: null,
                    handler.Kind))
                .ToArray();

            return new CqrsMcpCatalog(
                Available: true,
                HandlerCount: handlers.Length,
                RouteCount: 0,
                WarningCount: 0,
                Truncated: handlers.Length > limit,
                Handlers: handlers.Take(limit).ToArray(),
                Routes: []);
        }
        catch(Exception exception) {
            LogFailure("registration diagnostics", exception);
            return UnavailableCatalog();
        }
    }

    /// <summary>Explains one local route without exposing payloads or tenant data.</summary>
    /// <param name="messageType">Full or simple message type name.</param>
    public CqrsMcpRouteResult ExplainRoute(string messageType) {
        Guard.NotNullOrWhiteSpace(messageType);

        using var scope = _scopeFactory.CreateScope();
        var application = scope.ServiceProvider.GetService<ICqrsApplicationDiagnostics>();

        if(application is null) {
            return new CqrsMcpRouteResult(Available: false, Found: false, Route: null);
        }

        try {
            var route = application.Describe().Routes.FirstOrDefault(
                candidate => Matches(candidate.Message, messageType));

            return route is null
                ? new CqrsMcpRouteResult(Available: true, Found: false, Route: null)
                : new CqrsMcpRouteResult(
                    Available: true,
                    Found: true,
                    new CqrsMcpRoute(route.Message, route.Status, route.Handlers, route.Explanation));
        }
        catch(Exception exception) {
            LogFailure("route explanation", exception);
            return new CqrsMcpRouteResult(Available: false, Found: false, Route: null);
        }
    }

    /// <summary>Returns a capped, payload-free outbox health summary.</summary>
    /// <param name="limit">Optional row limit; defaults to <see cref="CqrsMcpOptions.MaxStoreRows"/>.</param>
    public Task<CqrsMcpStoreHealth> GetOutboxHealthAsync(int? limit = null) =>
        GetStoreHealthAsync("outbox", limit, static services => services.GetService<IOutboxAdminStore>());

    /// <summary>Returns a capped, payload-free dead-letter health summary.</summary>
    /// <param name="limit">Optional row limit; defaults to <see cref="CqrsMcpOptions.MaxStoreRows"/>.</param>
    public Task<CqrsMcpStoreHealth> GetDeadLetterHealthAsync(int? limit = null) =>
        GetStoreHealthAsync("dead-letters", limit, static services => services.GetService<IDeadLetterAdminStore>());

    /// <summary>Returns a capped, payload-free saga health summary.</summary>
    /// <param name="limit">Optional row limit; defaults to <see cref="CqrsMcpOptions.MaxStoreRows"/>.</param>
    public Task<CqrsMcpStoreHealth> GetSagaHealthAsync(int? limit = null) =>
        GetStoreHealthAsync("sagas", limit, static services => services.GetService<ISagaAdminStore>());

    /// <summary>Returns combined durable-store health for the operations resource.</summary>
    public async Task<CqrsMcpOperationsHealth> GetHealthAsync() {
        var outbox = await GetOutboxHealthAsync().ConfigureAwait(false);
        var deadLetters = await GetDeadLetterHealthAsync().ConfigureAwait(false);
        var sagas = await GetSagaHealthAsync().ConfigureAwait(false);

        return new CqrsMcpOperationsHealth(outbox, deadLetters, sagas);
    }

    /// <summary>Returns schema metadata from the optional registered schema source.</summary>
    /// <param name="messageType">Optional full or simple message type name.</param>
    public async Task<CqrsMcpSchemaCatalog> GetSchemaCatalogAsync(string? messageType = null) {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var source = scope.ServiceProvider.GetService<ICqrsMcpSchemaSource>();

        if(source is null) {
            return new CqrsMcpSchemaCatalog(Available: false, Found: false, Schemas: []);
        }

        try {
            var manifest = await source.GetManifestAsync().ConfigureAwait(false);

            if(manifest is null || manifest.Messages.Count == 0) {
                return new CqrsMcpSchemaCatalog(Available: true, Found: false, Schemas: []);
            }

            if(!string.IsNullOrWhiteSpace(messageType)) {
                var match = manifest.Messages.FirstOrDefault(
                    candidate => Matches(candidate.FullName, messageType) || Matches(candidate.Name, messageType));

                return match is null
                    ? new CqrsMcpSchemaCatalog(Available: true, Found: false, Schemas: [])
                    : new CqrsMcpSchemaCatalog(Available: true, Found: true, Schemas: [MapSchema(match, includeProperties: true)]);
            }

            var schemas = manifest.Messages
                .Take(CatalogLimit())
                .Select(static schema => MapSchema(schema, includeProperties: false))
                .ToArray();

            return new CqrsMcpSchemaCatalog(Available: true, Found: schemas.Length > 0, Schemas: schemas);
        }
        catch(Exception exception) {
            LogFailure("schema summary", exception);
            return new CqrsMcpSchemaCatalog(Available: false, Found: false, Schemas: []);
        }
    }

    /// <summary>Returns the public documentation links exposed to a client.</summary>
    public static CqrsMcpDocumentationLinks GetDocumentationLinks() =>
        new(
            Documentation: "https://tareknajem04.github.io/Jeninnet.CQRS/",
            TransportGuide: "https://tareknajem04.github.io/Jeninnet.CQRS/guides/transports.html",
            OperationsGuide: "https://tareknajem04.github.io/Jeninnet.CQRS/guides/operations.html",
            Package: "https://tareknajem04.github.io/Jeninnet.CQRS/packages/jeninnet-cqrs-mcp.html",
            SecurityWarning: "Run the server locally over stdio. Do not expose it remotely without authentication and a network boundary.");

    private async Task<CqrsMcpStoreHealth> GetStoreHealthAsync(
        string storeName,
        int? requestedLimit,
        Func<IServiceProvider, object?> resolveStore) {
        var limit = StoreLimit(requestedLimit);

        await using var scope = _scopeFactory.CreateAsyncScope();
        var store = resolveStore(scope.ServiceProvider);

        if(store is null) {
            return new CqrsMcpStoreHealth(storeName, Available: false, Count: 0, Truncated: false, Rows: []);
        }

        try {
            // Ask for one extra row so the response can distinguish "exactly limit rows"
            // from "more rows exist", even when the store obeys the filter.
            var filter = new AdminMessageFilter { Limit = limit + 1 };
            var rows = store switch {
                IOutboxAdminStore outbox => await outbox.ListAsync(filter).ConfigureAwait(false),
                IDeadLetterAdminStore deadLetters => await deadLetters.ListAsync(filter).ConfigureAwait(false),
                ISagaAdminStore sagas => await sagas.ListAsync(filter).ConfigureAwait(false),
                _ => []
            };

            var visibleRows = rows.Take(limit).ToArray();

            return new CqrsMcpStoreHealth(
                storeName,
                Available: true,
                Count: visibleRows.Length,
                Truncated: rows.Count > visibleRows.Length,
                Rows: visibleRows.Select(static row => new CqrsMcpMessage(
                    row.Key,
                    row.MessageType,
                    row.Status,
                    row.TimestampUtc,
                    row.Attempts,
                    row.ErrorType)).ToArray());
        }
        catch(Exception exception) {
            LogFailure($"{storeName} health", exception);
            return new CqrsMcpStoreHealth(storeName, Available: false, Count: 0, Truncated: false, Rows: []);
        }
    }

    private static CqrsMcpCatalog UnavailableCatalog() =>
        new(
            Available: false,
            HandlerCount: 0,
            RouteCount: 0,
            WarningCount: 0,
            Truncated: false,
            Handlers: [],
            Routes: []);

    private static CqrsMcpSchema MapSchema(MessageSchema schema, bool includeProperties) =>
        new(
            schema.FullName,
            schema.Name,
            schema.Version,
            schema.ContentType,
            schema.Owner,
            schema.Properties.Count,
            includeProperties
                ? schema.Properties.Take(200).Select(static property => new CqrsMcpSchemaProperty(
                    property.Name,
                    property.JsonType,
                    property.Required,
                    property.Nullable,
                    property.Format,
                    property.ItemJsonType,
                    property.ItemFormat,
                    property.EnumValues)).ToArray()
                : null);

    private static bool Matches(string candidate, string requested) =>
        string.Equals(candidate, requested, StringComparison.OrdinalIgnoreCase) ||
        string.Equals(SimpleName(candidate), requested, StringComparison.OrdinalIgnoreCase);

    private static string SimpleName(string value) {
        var separator = Math.Max(value.LastIndexOf('.'), value.LastIndexOf('+'));
        return separator >= 0 ? value[(separator + 1)..] : value;
    }

    private int CatalogLimit() => Math.Clamp(_options.Value.MaxCatalogItems, 1, 1000);

    private int StoreLimit(int? requestedLimit) =>
        Math.Clamp(requestedLimit ?? _options.Value.MaxStoreRows, 1, 100);

    private void LogFailure(string operation, Exception exception) {
        if(_logger is not null) {
            LogOperationFailure(_logger, operation, exception);
        }
    }

    [LoggerMessage(
        EventId = 1,
        Level = LogLevel.Warning,
        Message = "The read-only MCP operation '{Operation}' failed closed.")]
    private static partial void LogOperationFailure(ILogger logger, string operation, Exception exception);
}
