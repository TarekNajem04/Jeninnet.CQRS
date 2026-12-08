//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//

namespace Jeninnet.CQRS.Mcp.Extensions;

/// <summary>Registration helpers for the optional read-only CQRS MCP server.</summary>
public static class ServiceCollectionExtensions {
    /// <summary>
    /// Registers the read-only CQRS MCP tools and resources. The caller chooses the transport, for
    /// example <c>WithStdioServerTransport()</c>, and remains responsible for the host lifetime.
    /// </summary>
    /// <param name="services">The service collection.</param>
    /// <param name="configure">Optional read-only limits and feature switches.</param>
    /// <returns>The MCP server builder for transport and further MCP configuration.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="services"/> is null.</exception>
    public static IMcpServerBuilder AddCqrsMcpServer(
        this IServiceCollection services,
        Action<CqrsMcpOptions>? configure = null) {
        Guard.NotNull(services);

        services.AddOptions<CqrsMcpOptions>().Configure(options => configure?.Invoke(options));
        services.TryAddSingleton<CqrsMcpReadOnlyOperations>();

        return services
            .AddMcpServer(options => {
                options.ServerInfo = new Implementation {
                    Name = "Jeninnet.CQRS",
                    Version = typeof(CqrsMcpTools).Assembly.GetName().Version?.ToString() ?? "1.0.0.0"
                };
                options.ServerInstructions =
                    "Read-only CQRS operations. Never expose this server remotely without authentication. " +
                    "Payloads, headers, tenant ids, connection strings, and secrets are never returned.";
            })
            .WithToolsFromAssembly(typeof(CqrsMcpTools).Assembly)
            .WithResourcesFromAssembly(typeof(CqrsMcpResources).Assembly);
    }
}
