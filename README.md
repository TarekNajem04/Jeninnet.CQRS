<p align="center">
  <img src="https://raw.githubusercontent.com/TarekNajem04/Jeninnet.CQRS/main/assets/icon.png" alt="Jeninnet.CQRS icon" width="128" />
</p>

# Jeninnet.CQRS

> **Documentation:** <https://tareknajem04.github.io/Jeninnet.CQRS/> — guides, package reference,
> API docs, and migration notes.

[![CI](https://img.shields.io/github/actions/workflow/status/TarekNajem04/Jeninnet.CQRS/ci.yml?branch=main&label=CI)](https://github.com/TarekNajem04/Jeninnet.CQRS/actions/workflows/ci.yml)
[![Docs](https://img.shields.io/github/actions/workflow/status/TarekNajem04/Jeninnet.CQRS/docs-pages.yml?branch=main&label=docs)](https://tareknajem04.github.io/Jeninnet.CQRS/)
[![License: MIT](https://img.shields.io/github/license/TarekNajem04/Jeninnet.CQRS)](https://github.com/TarekNajem04/Jeninnet.CQRS/blob/main/LICENSE)
[![GitHub stars](https://img.shields.io/github/stars/TarekNajem04/Jeninnet.CQRS)](https://github.com/TarekNajem04/Jeninnet.CQRS/stargazers)
[![NuGet version](https://img.shields.io/nuget/vpre/Jeninnet.CQRS)](https://www.nuget.org/packages/Jeninnet.CQRS/)
[![NuGet downloads](https://img.shields.io/nuget/dt/Jeninnet.CQRS)](https://www.nuget.org/packages/Jeninnet.CQRS/)
[![Documentation](https://img.shields.io/badge/docs-online-1f6feb)](https://tareknajem04.github.io/Jeninnet.CQRS/)

![target frameworks](https://raw.githubusercontent.com/TarekNajem04/Jeninnet.CQRS/main/badges/frameworks.svg) ![packages](https://raw.githubusercontent.com/TarekNajem04/Jeninnet.CQRS/main/badges/packages.svg) ![parity](https://raw.githubusercontent.com/TarekNajem04/Jeninnet.CQRS/main/badges/architecture.svg)

## Documentation

- [Full documentation](https://tareknajem04.github.io/Jeninnet.CQRS/)
- [Getting started](https://tareknajem04.github.io/Jeninnet.CQRS/guides/getting-started.html)
- [Migrate from MediatR and MassTransit](https://tareknajem04.github.io/Jeninnet.CQRS/guides/migration-mediatr-masstransit.html)
- [Migrate from NServiceBus, Rebus, and CAP](https://tareknajem04.github.io/Jeninnet.CQRS/guides/migration-nservicebus-rebus-cap.html)
- [Jeninnet family sample](https://tareknajem04.github.io/Jeninnet.CQRS/guides/family-sample.html)
- [Package index](https://tareknajem04.github.io/Jeninnet.CQRS/packages.html)
- [API reference](https://tareknajem04.github.io/Jeninnet.CQRS/api/toc.html)
- [Release notes](https://github.com/TarekNajem04/Jeninnet.CQRS/blob/main/docs/releases/v1.0.0-preview.3.md)
- [Migrations and compatibility](https://github.com/TarekNajem04/Jeninnet.CQRS/blob/main/MIGRATIONS.md)
- [NuGet package](https://www.nuget.org/packages/Jeninnet.CQRS/)

- **Status:** `1.0.0-preview.3` is the current development preview (release preparation). The latest published package line is `1.0.0-preview.2` (2026-12-09). Until the first stable `1.0.0.0`, APIs may change or be removed without compatibility shims; see [MIGRATIONS](https://github.com/TarekNajem04/Jeninnet.CQRS/blob/main/MIGRATIONS.md).
- **Compatibility:** previews are development snapshots. There is **no source or binary compatibility guarantee between previews**; breaking changes are allowed and recorded in MIGRATIONS. Compatibility begins at `1.0.0.0` (SemVer after that).
- **Features:** 41 packable packages covering dispatch, durability, sagas, transports, contracts,
  observability, and tooling.
- **Target frameworks:** `net10.0` + `net11.0`; `netstandard2.0` for portable packages except the modern-only MQTT transport, and
  `net462` for the dispatch/observability surface.
- **Release notes / roadmap:**
  [CHANGELOG](https://github.com/TarekNajem04/Jeninnet.CQRS/blob/main/CHANGELOG.md) ·
  [ROADMAP](https://github.com/TarekNajem04/Jeninnet.CQRS/blob/main/ROADMAP.md) ·
  [MIGRATIONS](https://github.com/TarekNajem04/Jeninnet.CQRS/blob/main/MIGRATIONS.md)
- **Security:** report privately through GitHub Security Advisories.

A lightweight, modular CQRS framework for .NET: commands, queries, a unified broker,
source-generated handler registration, and opt-in pipeline behaviors (logging, error
handling, metrics, validation, transactions, caching, idempotency, resilience,
notifications, diagnostics, health checks, rate limiting, JSON/Newtonsoft/MessagePack wire
formats, payload encryption, sagas, request/response, persistent scheduling, multi-tenancy, multi-transport
riders, AWS SQS/SNS, Azure Service Bus/Azure Storage Queues/Kafka/RabbitMQ/MQTT/NATS/Redis/HTTP/SignalR/gRPC/Google Pub/Sub, SQL Server/PostgreSQL queue transports, and an optional read-only MCP operations server). 41 packable packages:
`net10.0` + `net11.0`, a `netstandard2.0` asset for portable packages except the modern-only MQTT
transport, and `net462` for the dispatch/observability surface (generators/analyzers are `netstandard2.0` only); the validation, result-adapter,
FluentValidation, EF Core, ASP.NET Core, and payload-encryption packages are framework-blocked
with dated ADRs.

## Install

```powershell
dotnet add package Jeninnet.CQRS --version 1.0.0-preview.2
dotnet add package Jeninnet.CQRS.Generators --version 1.0.0-preview.2
dotnet add package Microsoft.Extensions.DependencyInjection --version 11.0.0
```

The install commands target the latest published preview (`1.0.0-preview.2`). The package pages
and release notes describe the upcoming `1.0.0-preview.3` line.

The console example builds its own DI container; an ASP.NET Core host already provides
Microsoft.Extensions.DependencyInjection. Add behaviors a la carte
(`Jeninnet.CQRS.Validation`, `.Caching`, `.Resilience`, `.Idempotency`, ...).

## 30-line example

```csharp
using Jeninnet.CQRS.Extensions;
using Jeninnet.CQRS.Interfaces;
using Microsoft.Extensions.DependencyInjection;

var services = new ServiceCollection();
services.AddCqrs(); // source-generated: no runtime scan
using var provider = services.BuildServiceProvider();
using var scope = provider.CreateScope();
var broker = scope.ServiceProvider.GetRequiredService<ICqrsBroker>();

var id = await broker.DispatchAsync<AddProductCommand, int>(new("Gaming Laptop", 1500m));
var product = await broker.DispatchAsync<GetProductQuery, Product>(new(id));

public sealed record AddProductCommand(string Name, decimal Price) : ICommand<int>;
public sealed record GetProductQuery(int Id) : IQuery<Product>;
public sealed record Product(int Id, string Name, decimal Price);

public sealed class AddProductHandler : ICommandHandler<AddProductCommand, int> {
    public Task<int> HandleAsync(AddProductCommand command, CancellationToken ct) =>
        Task.FromResult(1);
}

public sealed class GetProductHandler : IQueryHandler<GetProductQuery, Product> {
    public Task<Product> HandleAsync(GetProductQuery query, CancellationToken ct) =>
        Task.FromResult(new Product(query.Id, "Gaming Laptop", 1500m));
}
```

## Samples

| Sample | Proves |
|---|---|
| `samples/Jeninnet.CQRS.Sample.Console` | Command + query through `AddCqrs()` with error-handling and metrics |
| `samples/Jeninnet.CQRS.Sample.WebApi` | Pipeline behind controllers, health checks, OpenAPI, SQLite idempotency |
| `samples/Jeninnet.CQRS.Sample.EndToEnd` | Validation failure, retry success, cache hit, idempotent replay — self-verified |
| `samples/Jeninnet.CQRS.Sample.AotSmoke` | NativeAOT trim proof for generated dispatch and deferred rehydration (stage → restart → replay) |
| `samples/Jeninnet.CQRS.Sample.MovieManagement` | Movie management port: CQRS, validation, localization (en/ar/nl), FileQuery poster scan, EF Core SQLite/SQL Server, and Font Awesome Blazor |

Each sample has run instructions in its own `README.md`.

## Supported frameworks

| Package group | Targets | Notes |
|---|---|---|
| Core, Caching, Idempotency, Resilience, Diagnostics, HealthChecks, Testing, Sagas | `net462`, `netstandard2.0`, `net10.0`, `net11.0` | Dispatch pipeline and in-memory stores; `net462` is a supported but frozen surface (ADR-0006). |
| ClaimCheck (Amazon S3, Azure Blob, FileSystem) | `netstandard2.0`, `net10.0`, `net11.0` | Content-addressed payload storage; provider SDKs ship `netstandard2.0` legs. |
| `Jeninnet.CQRS.Contracts` | `netstandard2.0`, `net10.0`, `net11.0` | Zero-dependency message markers and metadata; handler interfaces stay in core (ADR-0009). |
| Transports (AWS SQS/SNS, Azure Service Bus, Azure Storage Queues, Google Pub/Sub, HTTP, Kafka, NATS, RabbitMQ, Redis, SQL Server, PostgreSQL) | `netstandard2.0`, `net10.0`, `net11.0` | Broker SDKs ship `netstandard2.0` legs. |
| `Jeninnet.CQRS.Transport.Mqtt` | `net10.0`, `net11.0` | MQTTnet 5; legacy `netstandard2.0` users pin `1.0.0-preview.2` (ADR-0011). |
| `Jeninnet.CQRS.Transport.SignalR` | `net10.0`, `net11.0` | Relay hub uses the ASP.NET Core shared framework (ADR-0010). |
| `Jeninnet.CQRS.Transport.Grpc` | `net10.0`, `net11.0` | gRPC server and client use the ASP.NET Core shared framework and HTTP/2; no `netstandard2.0` asset. |
| Serialization (MessagePack, Newtonsoft.Json) | `netstandard2.0`, `net10.0`, `net11.0` | Optional wire formats. |
| `Jeninnet.CQRS.Idempotency.EntityFrameworkCore` | `net10.0;net11.0` | EF Core uses framework-specific package versions; no `netstandard2.0`/`net462` asset (ADR-0004). |
| `Jeninnet.CQRS.Sagas.EntityFrameworkCore` | `net10.0;net11.0` | EF Core uses framework-specific package versions; no `netstandard2.0`/`net462` asset (ADR-0004). |
| `Jeninnet.CQRS.Validation` + three result adapters | `net10.0`, `net11.0` | Blocked by `Jeninnet.Validation.Abstractions` (ADR-0001/0002); no net462/netstandard2.0. |
| `Jeninnet.CQRS.FluentValidation` | `net10.0`, `net11.0` | FluentValidation 12 is net8-only (ADR-0003). |
| `Jeninnet.CQRS.AspNetCore` | `net10.0`, `net11.0` | ASP.NET Core shared framework has no netstandard2.0/net462 (ADR-0005). |
| `Jeninnet.CQRS.Encryption` | `net10.0`, `net11.0` | Platform AES-GCM; no `netstandard2.0`/`net462` asset. |
| `Jeninnet.CQRS.Mcp` | `net10.0`, `net11.0` | Optional read-only MCP server; the MCP SDK uses reflection/JSON serialization and is outside the NativeAOT claim. |
| Analyzers and Generators (`Jeninnet.CQRS.Analyzers`, `Jeninnet.CQRS.Generators`) | `netstandard2.0` | Roslyn assets, runtime-agnostic by design. |
| `Jeninnet.CQRS.Cli` | `net10.0`, `net11.0` | Global developer tool; not a runtime dependency. |
| Samples | `net11.0` (`WebApi`, `AotSmoke`), `net10.0;net11.0` (Console, EndToEnd) | Demos only, never packed. |

The shared multi-runtime set is defined once as `RuntimeTargetFrameworks` in `Directory.Build.props`.
Packages that follow the standard set use `$(RuntimeTargetFrameworks)`; packages that need fewer or
extra target frameworks keep an explicit list and explain the exception. The TFM matrix gate rejects
a project that hardcodes the standard set instead of using the shared property.

## Quality gates

- `dotnet test` runs the full suite; the coverage job enforces the configured line-coverage floor.
- A nightly Stryker.NET gate mutates the dispatch core, resilience wrappers, idempotency, testing
  kit, and saga dispatcher. `scripts/mutation/run-all.ps1` enforces each config's floor and writes
  `artifacts/mutation/dashboard.md`/`.json` with survivors grouped by mutator; CI uploads it.
  The measured floor table and exclusions are in `tests/Mutation/README.md`. Mutation runs are
  intentionally nightly, not per-PR.

**Quality gates:** the full build, test, format, analyzer, DocFX, AOT, package, and benchmark
gates run in CI. Release history is in
[CHANGELOG](https://github.com/TarekNajem04/Jeninnet.CQRS/blob/main/CHANGELOG.md); delivery
direction is in [ROADMAP](https://github.com/TarekNajem04/Jeninnet.CQRS/blob/main/ROADMAP.md).

Support policy: community support is provided through GitHub issues and feature requests only; there
is no paid support, SLA, or guaranteed response time. Security fixes cover the current and previous
major versions. See [ADR-0016](https://github.com/TarekNajem04/Jeninnet.CQRS/blob/main/docs/adr/ADR-0016-community-support-boundary.md).
