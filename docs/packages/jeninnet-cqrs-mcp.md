# Jeninnet.CQRS.Mcp

Optional, read-only [Model Context Protocol](https://modelcontextprotocol.io/) server for CQRS
operations.

## When to use

- Use this package when a local operator or coding agent needs read-only visibility into a running
  CQRS application through MCP.
- Do not add it before the diagnostics or admin stores you want to expose are registered, and do not
  expose it remotely without authentication and a network boundary.

## Install

```powershell
dotnet add package Jeninnet.CQRS.Mcp --version 1.0.0-preview.3
```

Add `Microsoft.Extensions.Hosting` to the host application if it is not already present.

## Target frameworks

`net10.0;net11.0`

## Dependencies

Package references:

- `ModelContextProtocol` 2.4.1
- `ModelContextProtocol.Core` 2.4.1 (transitive)
- `Microsoft.Extensions.AI.Abstractions` 10.11.0 (transitive)

Project references:

- `Jeninnet.CQRS`
- `Jeninnet.CQRS.Diagnostics`

## Package guide

Operators and coding agents can inspect a running system without shell access or write privileges:

- registered handlers and local routes;
- route explanations;
- message schema metadata;
- outbox, dead-letter, and saga health;
- public documentation links.

The package reuses the existing `ICqrsApplicationDiagnostics`, `ICqrsRegistrationDiagnostics`,
`ICqrsRoutingDiagnostics`, admin store contracts, and schema manifest. It does not query stores
directly and does not add MCP support to the core dispatcher.

## Setup

```csharp
using Jeninnet.CQRS.Diagnostics;
using Jeninnet.CQRS.Mcp;
using Jeninnet.CQRS.Mcp.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

var builder = Host.CreateApplicationBuilder(args);

builder.Logging.AddConsole(options => options.LogToStandardErrorThreshold = LogLevel.Trace);

builder.Services.AddSingleton<ICqrsApplicationDiagnostics, MyApplicationDiagnostics>();
builder.Services.AddSingleton<ICqrsMcpSchemaSource, MySchemaSource>();

builder.Services
    .AddCqrsMcpServer(options => {
        options.MaxCatalogItems = 200;
        options.MaxStoreRows = 20;
    })
    .WithStdioServerTransport();

await builder.Build().RunAsync();
```

The application chooses the transport. The package registers the tools and resources; it does not
start a host or a listener by itself.

## MCP surface

### Tools

| Name | Result |
|---|---|
| `cqrs_handler_catalog` | Handler and route catalog, capped by `MaxCatalogItems`. |
| `cqrs_route_explanation` | One route by full or simple message type. |
| `cqrs_outbox_health` | Capped outbox rows. |
| `cqrs_dead_letter_health` | Capped dead-letter rows. |
| `cqrs_saga_health` | Capped saga rows. |
| `cqrs_schema_summary` | Schema metadata from `ICqrsMcpSchemaSource`. |
| `cqrs_documentation_links` | Public docs and the local-only warning. |

### Resources

- `cqrs://operations/catalog`
- `cqrs://operations/health`
- `cqrs://operations/schemas`
- `cqrs://docs/links`

## Read-only and redaction guarantees

- All tools are marked `ReadOnly`, `Idempotent`, non-destructive, and closed-world.
- Store rows expose only key, message type, status, timestamp, attempts, and error type.
- Payloads, headers, tenant ids, connection strings, error messages, and secrets are never mapped
  into a response.
- A missing store or diagnostics service returns `available: false` instead of throwing or
  substituting data.
- There are no replay, purge, terminate, compensate, reschedule, or cancel tools.

## Security

Run the server locally over **stdio**. Do not expose it remotely without authentication,
authorization, and a network boundary. The documentation links tool carries the same warning.

## Limits

- `MaxCatalogItems`: 1–1000, default 200.
- `MaxStoreRows`: 1–100, default 20.
- Schema properties are capped at 200 per message for the single-message summary.

## AOT

The MCP SDK and the ASP.NET Core/Microsoft.Extensions stack use reflection and JSON serialization.
This package is outside the NativeAOT certification.

## API reference

- [API reference](xref:Jeninnet.CQRS.Mcp)

## Links

- [Package index](../packages.md)
- [NuGet package](https://www.nuget.org/packages/Jeninnet.CQRS.Mcp/)
- [Source](https://github.com/TarekNajem04/Jeninnet.CQRS/tree/main/src/Jeninnet.CQRS.Mcp)
- [Package README](https://github.com/TarekNajem04/Jeninnet.CQRS/blob/main/src/Jeninnet.CQRS.Mcp/README.md)
- [Release notes](../releases/v1.0.0-preview.2.md)

## Related packages

- [Diagnostics package](jeninnet-cqrs-diagnostics.md)
- [Operations guide](../guides/operations.md)
- [Transport guide](../guides/transports.md)

## License

MIT. See [LICENSE](https://github.com/TarekNajem04/Jeninnet.CQRS/blob/main/LICENSE).
