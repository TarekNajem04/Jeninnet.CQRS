//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//

namespace Jeninnet.CQRS.Mcp;

/// <summary>
/// Optional source of message schema metadata for the read-only MCP server.
/// </summary>
/// <remarks>
/// The MCP package never inspects application assemblies itself. Register an implementation that
/// returns a schema manifest produced by the existing schema tooling or a committed baseline.
/// </remarks>
public interface ICqrsMcpSchemaSource {
    /// <summary>Returns the current schema manifest, or <see langword="null"/> when unavailable.</summary>
    /// <param name="cancellationToken">Cancels the read.</param>
    ValueTask<MessageSchemaManifest?> GetManifestAsync(CancellationToken cancellationToken = default);
}
