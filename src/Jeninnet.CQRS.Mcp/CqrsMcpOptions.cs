//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//

namespace Jeninnet.CQRS.Mcp;

/// <summary>
/// Options for the read-only CQRS MCP server.
/// </summary>
public sealed class CqrsMcpOptions {
    /// <summary>Gets or sets the maximum number of handlers and routes returned by the catalog tool.</summary>
    public int MaxCatalogItems { get; set; } = 200;

    /// <summary>Gets or sets the default number of durable-store rows returned by a health tool.</summary>
    public int MaxStoreRows { get; set; } = 20;
}
