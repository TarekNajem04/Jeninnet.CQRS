//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//

namespace Jeninnet.CQRS.Mcp;

/// <summary>Read-only MCP resources for CQRS operations.</summary>
[McpServerResourceType]
[System.Diagnostics.CodeAnalysis.SuppressMessage(
    "Minor Code Smell",
    "S1075:URIs should not be hardcoded",
    Justification = "MCP resource URIs are protocol identifiers registered in attributes, not configurable endpoints.")]
public static class CqrsMcpResources {
    private const string CatalogUri = "cqrs://operations/catalog";
    private const string HealthUri = "cqrs://operations/health";
    private const string SchemasUri = "cqrs://operations/schemas";
    private const string DocsUri = "cqrs://docs/links";

    /// <summary>Returns the handler and route catalog.</summary>
    [McpServerResource(
        UriTemplate = CatalogUri,
        Name = "CQRS operations catalog",
        MimeType = "application/json")]
    [Description("Read-only handler and route catalog without payloads, headers, tenant ids, or secrets.")]
    public static ResourceContents Catalog(CqrsMcpReadOnlyOperations operations) {
        Guard.NotNull(operations);
        return JsonResource(CatalogUri, operations.GetCatalog());
    }

    /// <summary>Returns combined outbox, dead-letter, and saga health.</summary>
    [McpServerResource(
        UriTemplate = HealthUri,
        Name = "CQRS durable-store health",
        MimeType = "application/json")]
    [Description("Capped outbox, dead-letter, and saga health without payloads, headers, tenant ids, or error messages.")]
    public static async Task<ResourceContents> HealthAsync(CqrsMcpReadOnlyOperations operations) {
        Guard.NotNull(operations);
        var health = await operations.GetHealthAsync().ConfigureAwait(false);
        return JsonResource(HealthUri, health);
    }

    /// <summary>Returns the message schema summary.</summary>
    [McpServerResource(
        UriTemplate = SchemasUri,
        Name = "CQRS message schemas",
        MimeType = "application/json")]
    [Description("Message schema metadata from the optional read-only schema source.")]
    public static async Task<ResourceContents> SchemasAsync(CqrsMcpReadOnlyOperations operations) {
        Guard.NotNull(operations);
        var schemas = await operations.GetSchemaCatalogAsync().ConfigureAwait(false);
        return JsonResource(SchemasUri, schemas);
    }

    /// <summary>Returns public documentation links and the local-only security warning.</summary>
    [McpServerResource(
        UriTemplate = DocsUri,
        Name = "CQRS documentation links",
        MimeType = "application/json")]
    [Description("Public CQRS documentation links and the local-only security warning.")]
    public static ResourceContents DocumentationLinks(CqrsMcpReadOnlyOperations operations) {
        Guard.NotNull(operations);
        return JsonResource(DocsUri, CqrsMcpReadOnlyOperations.GetDocumentationLinks());
    }

    private static TextResourceContents JsonResource(string uri, object value) =>
        new() {
            Uri = uri,
            MimeType = "application/json",
            Text = CqrsMcpJson.Serialize(value)
        };
}

internal static class CqrsMcpJson {
    private static readonly JsonSerializerOptions _options = new() {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        WriteIndented = true
    };

    internal static string Serialize<T>(T value) => JsonSerializer.Serialize(value, _options);
}
