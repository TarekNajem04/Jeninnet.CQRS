//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//

namespace Jeninnet.CQRS.Mcp;

/// <summary>One handler in the read-only MCP catalog.</summary>
public sealed record CqrsMcpHandler(string Handler, string Message, string? Result, string Kind);

/// <summary>One local route in the read-only MCP catalog.</summary>
public sealed record CqrsMcpRoute(string Message, string Status, IReadOnlyList<string> Handlers, string? Explanation);

/// <summary>The read-only handler and route catalog.</summary>
public sealed record CqrsMcpCatalog(
    bool Available,
    int HandlerCount,
    int RouteCount,
    int WarningCount,
    bool Truncated,
    IReadOnlyList<CqrsMcpHandler> Handlers,
    IReadOnlyList<CqrsMcpRoute> Routes);

/// <summary>The result of one route explanation request.</summary>
public sealed record CqrsMcpRouteResult(bool Available, bool Found, CqrsMcpRoute? Route);

/// <summary>One safe durable-store row. Payloads, headers, tenant ids, and error messages are omitted.</summary>
public sealed record CqrsMcpMessage(
    string Key,
    string MessageType,
    string Status,
    DateTimeOffset? TimestampUtc,
    int Attempts,
    string? ErrorType);

/// <summary>Health for one durable store. The list is capped by the configured row limit.</summary>
public sealed record CqrsMcpStoreHealth(
    string Store,
    bool Available,
    int Count,
    bool Truncated,
    IReadOnlyList<CqrsMcpMessage> Rows);

/// <summary>Combined read-only health for the durable stores exposed by the MCP server.</summary>
public sealed record CqrsMcpOperationsHealth(
    CqrsMcpStoreHealth Outbox,
    CqrsMcpStoreHealth DeadLetters,
    CqrsMcpStoreHealth Sagas);

/// <summary>One message schema summary. Payloads and live data are never included.</summary>
public sealed record CqrsMcpSchema(
    string FullName,
    string Name,
    int Version,
    string ContentType,
    string? Owner,
    int PropertyCount,
    IReadOnlyList<CqrsMcpSchemaProperty>? Properties = null);

/// <summary>One schema property summary.</summary>
public sealed record CqrsMcpSchemaProperty(
    string Name,
    string JsonType,
    bool Required,
    bool Nullable,
    string? Format,
    string? ItemJsonType,
    string? ItemFormat,
    IReadOnlyList<string>? EnumValues);

/// <summary>The result of a schema summary request.</summary>
public sealed record CqrsMcpSchemaCatalog(bool Available, bool Found, IReadOnlyList<CqrsMcpSchema> Schemas);

/// <summary>Documentation links returned to an MCP client.</summary>
public sealed record CqrsMcpDocumentationLinks(
    string Documentation,
    string TransportGuide,
    string OperationsGuide,
    string Package,
    string SecurityWarning);
