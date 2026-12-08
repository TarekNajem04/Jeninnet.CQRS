# Jeninnet.CQRS.Mcp

Optional, read-only Model Context Protocol (MCP) server for CQRS operations. It exposes the
handlers, routes, schema metadata, and durable-store health that already exist in
`Jeninnet.CQRS.Diagnostics` and the admin store contracts. It does not read store payloads and does
not expose replay, purge, terminate, compensate, or any other write operation.

## Requirements

- .NET 10.0 or .NET 11.0.
- `ModelContextProtocol` 2.4.x (the package pins 2.4.1).

## Installation

```bash
dotnet add package Jeninnet.CQRS.Mcp --version 1.0.0-preview.2
```

Add `Microsoft.Extensions.Hosting` to the host application if it is not already present.

## Minimal stdio host

```csharp
using Jeninnet.CQRS.Diagnostics;
using Jeninnet.CQRS.Mcp;
using Jeninnet.CQRS.Mcp.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

var builder = Host.CreateApplicationBuilder(args);

// Keep stdout for MCP JSON-RPC; logs go to stderr.
builder.Logging.AddConsole(options => options.LogToStandardErrorThreshold = LogLevel.Trace);

// Optional: the catalog and route tools use these diagnostics when registered.
builder.Services.AddSingleton<ICqrsApplicationDiagnostics, MyApplicationDiagnostics>();

// Optional: schema metadata comes from an application-provided source.
builder.Services.AddSingleton<ICqrsMcpSchemaSource, MySchemaSource>();

builder.Services
    .AddCqrsMcpServer(options => {
        options.MaxCatalogItems = 200;
        options.MaxStoreRows = 20;
    })
    .WithStdioServerTransport();

await builder.Build().RunAsync();
```

Register the durable admin stores (`IOutboxAdminStore`, `IDeadLetterAdminStore`, `ISagaAdminStore`)
when the host has them. A missing store is reported as `available: false`; it never falls back to a
different store or a fabricated result.

## Tools

| Tool | Read-only result |
|---|---|
| `cqrs_handler_catalog` | Handlers, local routes, and warning count. |
| `cqrs_route_explanation` | One route by full or simple message type. |
| `cqrs_outbox_health` | Capped outbox rows without payloads, headers, tenant ids, or error messages. |
| `cqrs_dead_letter_health` | Capped dead-letter rows with the same redaction. |
| `cqrs_saga_health` | Capped saga rows with the same redaction. |
| `cqrs_schema_summary` | Schema metadata from the registered `ICqrsMcpSchemaSource`. |
| `cqrs_documentation_links` | Public documentation links and the local-only warning. |

Resources are available at `cqrs://operations/catalog`, `cqrs://operations/health`,
`cqrs://operations/schemas`, and `cqrs://docs/links`.

## Security

- Prefer **stdio** for local operator and coding-agent access.
- Do not expose the server remotely without authentication, authorization, and a network boundary.
- Responses omit payloads, headers, tenant identifiers, connection strings, error messages, and
  secrets. Only stable identifiers, type names, statuses, timestamps, counts, and schema metadata
  are returned.
- All tools are marked read-only, idempotent, non-destructive, and closed-world.
- A missing admin store fails closed with `available: false`.

## Limits and AOT

`MaxCatalogItems` is clamped to 1–1000. `MaxStoreRows` is clamped to 1–100. The MCP SDK and the
ASP.NET Core/Microsoft.Extensions stack use reflection and JSON serialization; this package is
outside the NativeAOT certification.

## Related packages

- `Jeninnet.CQRS.Diagnostics` — OpenTelemetry and registration/routing diagnostics.
- `Jeninnet.CQRS` — admin store contracts and read models.
- [Documentation](https://tareknajem04.github.io/Jeninnet.CQRS/)
- [Package index](https://tareknajem04.github.io/Jeninnet.CQRS/packages.html)

## License

MIT. See [LICENSE](https://github.com/TarekNajem04/Jeninnet.CQRS/blob/main/LICENSE).
