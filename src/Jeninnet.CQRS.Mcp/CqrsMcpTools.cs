//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//

namespace Jeninnet.CQRS.Mcp;

/// <summary>Read-only MCP tools for CQRS operations.</summary>
[McpServerToolType]
public static class CqrsMcpTools {
    /// <summary>Lists handlers and routes without payloads, headers, tenant ids, or secrets.</summary>
    [McpServerTool(Name = "cqrs_handler_catalog", ReadOnly = true, Destructive = false, Idempotent = true, OpenWorld = false)]
    [Description("Lists registered CQRS handlers and local routes. Payloads, headers, tenant ids, and secrets are never returned.")]
    public static CqrsMcpCatalog HandlerCatalog(CqrsMcpReadOnlyOperations operations) {
        Guard.NotNull(operations);
        return operations.GetCatalog();
    }

    /// <summary>Explains one local route by full or simple message type name.</summary>
    [McpServerTool(Name = "cqrs_route_explanation", ReadOnly = true, Destructive = false, Idempotent = true, OpenWorld = false)]
    [Description("Explains one local CQRS route by full or simple message type name.")]
    public static CqrsMcpRouteResult RouteExplanation(
        [Description("Full or simple message type name, for example OrderPlaced.")] string messageType,
        CqrsMcpReadOnlyOperations operations) {
        Guard.NotNull(operations);
        return operations.ExplainRoute(messageType);
    }

    /// <summary>Returns a capped, payload-free outbox health summary.</summary>
    [McpServerTool(Name = "cqrs_outbox_health", ReadOnly = true, Destructive = false, Idempotent = true, OpenWorld = false)]
    [Description("Returns a capped outbox health summary without payloads, headers, tenant ids, or error messages.")]
    public static Task<CqrsMcpStoreHealth> OutboxHealth(
        CqrsMcpReadOnlyOperations operations,
        [Description("Optional row limit, at most 100.")] int? limit = null) {
        Guard.NotNull(operations);
        return operations.GetOutboxHealthAsync(limit);
    }

    /// <summary>Returns a capped, payload-free dead-letter health summary.</summary>
    [McpServerTool(Name = "cqrs_dead_letter_health", ReadOnly = true, Destructive = false, Idempotent = true, OpenWorld = false)]
    [Description("Returns a capped dead-letter health summary without payloads, headers, tenant ids, or error messages.")]
    public static Task<CqrsMcpStoreHealth> DeadLetterHealth(
        CqrsMcpReadOnlyOperations operations,
        [Description("Optional row limit, at most 100.")] int? limit = null) {
        Guard.NotNull(operations);
        return operations.GetDeadLetterHealthAsync(limit);
    }

    /// <summary>Returns a capped, payload-free saga health summary.</summary>
    [McpServerTool(Name = "cqrs_saga_health", ReadOnly = true, Destructive = false, Idempotent = true, OpenWorld = false)]
    [Description("Returns a capped saga health summary without payloads, headers, tenant ids, or error messages.")]
    public static Task<CqrsMcpStoreHealth> SagaHealth(
        CqrsMcpReadOnlyOperations operations,
        [Description("Optional row limit, at most 100.")] int? limit = null) {
        Guard.NotNull(operations);
        return operations.GetSagaHealthAsync(limit);
    }

    /// <summary>Returns schema metadata from the optional schema source.</summary>
    [McpServerTool(Name = "cqrs_schema_summary", ReadOnly = true, Destructive = false, Idempotent = true, OpenWorld = false)]
    [Description("Returns message schema metadata from the registered read-only schema source. No live payloads are read.")]
    public static Task<CqrsMcpSchemaCatalog> SchemaSummary(
        CqrsMcpReadOnlyOperations operations,
        [Description("Optional full or simple message type name.")] string? messageType = null) {
        Guard.NotNull(operations);
        return operations.GetSchemaCatalogAsync(messageType);
    }

    /// <summary>Returns public documentation links and the local-only security warning.</summary>
    [McpServerTool(Name = "cqrs_documentation_links", ReadOnly = true, Destructive = false, Idempotent = true, OpenWorld = false)]
    [Description("Returns the public CQRS documentation links and the local-only security warning.")]
    public static CqrsMcpDocumentationLinks DocumentationLinks(CqrsMcpReadOnlyOperations operations) {
        Guard.NotNull(operations);
        return CqrsMcpReadOnlyOperations.GetDocumentationLinks();
    }
}
