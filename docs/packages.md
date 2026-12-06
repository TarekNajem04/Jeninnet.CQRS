# Packages

**Current preview:** `1.0.0-preview.2` — 36 packages.

Every package has a dedicated documentation page in this folder and is also documented from XML comments in the [API reference](xref:Jeninnet.CQRS). The package README shipped inside each NuGet package remains the package-level source of truth.

## Package catalogue

| Package | Purpose | Documentation |
|---|---|---|
| `Jeninnet.CQRS` | Source-generated CQRS broker, dispatchers, pipeline behaviors, durable stores, sagas, scheduling, tenancy, and transport abstractions for .NET. | [Docs](packages/jeninnet-cqrs.md) · [Source](https://github.com/TarekNajem04/Jeninnet.CQRS/tree/main/src/Jeninnet.CQRS) |
| `Jeninnet.CQRS.Analyzers` | Roslyn compile-time misuse analyzers for Jeninnet.CQRS handlers. | [Docs](packages/jeninnet-cqrs-analyzers.md) · [Source](https://github.com/TarekNajem04/Jeninnet.CQRS/tree/main/src/Jeninnet.CQRS.Analyzers) |
| `Jeninnet.CQRS.AspNetCore` | ASP.NET Core minimal-API endpoint mapping for the Jeninnet CQRS broker. | [Docs](packages/jeninnet-cqrs-aspnetcore.md) · [Source](https://github.com/TarekNajem04/Jeninnet.CQRS/tree/main/src/Jeninnet.CQRS.AspNetCore) |
| `Jeninnet.CQRS.Caching` | CQRS pipeline integration for the Jeninnet caching engine. | [Docs](packages/jeninnet-cqrs-caching.md) · [Source](https://github.com/TarekNajem04/Jeninnet.CQRS/tree/main/src/Jeninnet.CQRS.Caching) |
| `Jeninnet.CQRS.Cli` | Developer diagnostics CLI for handler discovery, local routing, codegen previews, and environment checks. | [Docs](packages/jeninnet-cqrs-cli.md) · [Source](https://github.com/TarekNajem04/Jeninnet.CQRS/tree/main/src/Jeninnet.CQRS.Cli) |
| `Jeninnet.CQRS.ClaimCheck.AmazonS3` | Amazon S3 claim-check provider for the Jeninnet CQRS pipeline. | [Docs](packages/jeninnet-cqrs-claimcheck-amazons3.md) · [Source](https://github.com/TarekNajem04/Jeninnet.CQRS/tree/main/src/Jeninnet.CQRS.ClaimCheck.AmazonS3) |
| `Jeninnet.CQRS.ClaimCheck.AzureBlob` | Azure Blob Storage claim-check provider for the Jeninnet CQRS pipeline. | [Docs](packages/jeninnet-cqrs-claimcheck-azureblob.md) · [Source](https://github.com/TarekNajem04/Jeninnet.CQRS/tree/main/src/Jeninnet.CQRS.ClaimCheck.AzureBlob) |
| `Jeninnet.CQRS.ClaimCheck.FileSystem` | File-system claim-check provider for the Jeninnet CQRS pipeline. | [Docs](packages/jeninnet-cqrs-claimcheck-filesystem.md) · [Source](https://github.com/TarekNajem04/Jeninnet.CQRS/tree/main/src/Jeninnet.CQRS.ClaimCheck.FileSystem) |
| `Jeninnet.CQRS.Contracts` | Zero-dependency message contracts for Jeninnet CQRS producers and consumers. | [Docs](packages/jeninnet-cqrs-contracts.md) · [Source](https://github.com/TarekNajem04/Jeninnet.CQRS/tree/main/src/Jeninnet.CQRS.Contracts) |
| `Jeninnet.CQRS.Diagnostics` | CQRS pipeline integration for OpenTelemetry tracing and metrics. | [Docs](packages/jeninnet-cqrs-diagnostics.md) · [Source](https://github.com/TarekNajem04/Jeninnet.CQRS/tree/main/src/Jeninnet.CQRS.Diagnostics) |
| `Jeninnet.CQRS.FluentValidation` | FluentValidation 12 adapter for the Jeninnet CQRS validation pipeline. | [Docs](packages/jeninnet-cqrs-fluentvalidation.md) · [Source](https://github.com/TarekNajem04/Jeninnet.CQRS/tree/main/src/Jeninnet.CQRS.FluentValidation) |
| `Jeninnet.CQRS.Generators` | Compile-time CQRS handler registration source generator for Jeninnet.CQRS. | [Docs](packages/jeninnet-cqrs-generators.md) · [Source](https://github.com/TarekNajem04/Jeninnet.CQRS/tree/main/src/Jeninnet.CQRS.Generators) |
| `Jeninnet.CQRS.HealthChecks` | CQRS pipeline integration for Microsoft.Extensions.Diagnostics.HealthChecks. | [Docs](packages/jeninnet-cqrs-healthchecks.md) · [Source](https://github.com/TarekNajem04/Jeninnet.CQRS/tree/main/src/Jeninnet.CQRS.HealthChecks) |
| `Jeninnet.CQRS.Idempotency` | CQRS pipeline integration for the Jeninnet idempotency engine. | [Docs](packages/jeninnet-cqrs-idempotency.md) · [Source](https://github.com/TarekNajem04/Jeninnet.CQRS/tree/main/src/Jeninnet.CQRS.Idempotency) |
| `Jeninnet.CQRS.Idempotency.EntityFrameworkCore` | Durable Entity Framework Core idempotency store for the Jeninnet CQRS pipeline. | [Docs](packages/jeninnet-cqrs-idempotency-entityframeworkcore.md) · [Source](https://github.com/TarekNajem04/Jeninnet.CQRS/tree/main/src/Jeninnet.CQRS.Idempotency.EntityFrameworkCore) |
| `Jeninnet.CQRS.Resilience` | CQRS pipeline integration for the Jeninnet resilience engine. | [Docs](packages/jeninnet-cqrs-resilience.md) · [Source](https://github.com/TarekNajem04/Jeninnet.CQRS/tree/main/src/Jeninnet.CQRS.Resilience) |
| `Jeninnet.CQRS.Results.CSharpFunctionalExtensions` | CSharpFunctionalExtensions result adapter for the Jeninnet CQRS validation pipeline. | [Docs](packages/jeninnet-cqrs-results-csharpfunctionalextensions.md) · [Source](https://github.com/TarekNajem04/Jeninnet.CQRS/tree/main/src/Jeninnet.CQRS.Results.CSharpFunctionalExtensions) |
| `Jeninnet.CQRS.Results.ErrorOr` | ErrorOr result adapter for the Jeninnet CQRS validation pipeline. | [Docs](packages/jeninnet-cqrs-results-erroror.md) · [Source](https://github.com/TarekNajem04/Jeninnet.CQRS/tree/main/src/Jeninnet.CQRS.Results.ErrorOr) |
| `Jeninnet.CQRS.Results.FluentResults` | FluentResults result adapter for the Jeninnet CQRS validation pipeline. | [Docs](packages/jeninnet-cqrs-results-fluentresults.md) · [Source](https://github.com/TarekNajem04/Jeninnet.CQRS/tree/main/src/Jeninnet.CQRS.Results.FluentResults) |
| `Jeninnet.CQRS.Sagas` | Saga state machines, correlation, and in-memory persistence for the Jeninnet CQRS pipeline. | [Docs](packages/jeninnet-cqrs-sagas.md) · [Source](https://github.com/TarekNajem04/Jeninnet.CQRS/tree/main/src/Jeninnet.CQRS.Sagas) |
| `Jeninnet.CQRS.Sagas.EntityFrameworkCore` | Entity Framework Core persistence for Jeninnet CQRS sagas. | [Docs](packages/jeninnet-cqrs-sagas-entityframeworkcore.md) · [Source](https://github.com/TarekNajem04/Jeninnet.CQRS/tree/main/src/Jeninnet.CQRS.Sagas.EntityFrameworkCore) |
| `Jeninnet.CQRS.Serialization.MessagePack` | MessagePack message format for the Jeninnet CQRS pipeline. | [Docs](packages/jeninnet-cqrs-serialization-messagepack.md) · [Source](https://github.com/TarekNajem04/Jeninnet.CQRS/tree/main/src/Jeninnet.CQRS.Serialization.MessagePack) |
| `Jeninnet.CQRS.Serialization.NewtonsoftJson` | Newtonsoft.Json message format for the Jeninnet CQRS pipeline. | [Docs](packages/jeninnet-cqrs-serialization-newtonsoftjson.md) · [Source](https://github.com/TarekNajem04/Jeninnet.CQRS/tree/main/src/Jeninnet.CQRS.Serialization.NewtonsoftJson) |
| `Jeninnet.CQRS.Testing` | CQRS pipeline testing kit: recording broker and specification-style assertions. | [Docs](packages/jeninnet-cqrs-testing.md) · [Source](https://github.com/TarekNajem04/Jeninnet.CQRS/tree/main/src/Jeninnet.CQRS.Testing) |
| `Jeninnet.CQRS.Transport.Aws` | SQS/SNS transport for the Jeninnet CQRS pipeline. | [Docs](packages/jeninnet-cqrs-transport-aws.md) · [Source](https://github.com/TarekNajem04/Jeninnet.CQRS/tree/main/src/Jeninnet.CQRS.Transport.Aws) |
| `Jeninnet.CQRS.Transport.AzureServiceBus` | Azure Service Bus transport for the Jeninnet CQRS pipeline. | [Docs](packages/jeninnet-cqrs-transport-azureservicebus.md) · [Source](https://github.com/TarekNajem04/Jeninnet.CQRS/tree/main/src/Jeninnet.CQRS.Transport.AzureServiceBus) |
| `Jeninnet.CQRS.Transport.GooglePubSub` | Google Cloud Pub/Sub transport for the Jeninnet CQRS pipeline with ordering keys and dead-letter topics. | [Docs](packages/jeninnet-cqrs-transport-googlepubsub.md) · [Source](https://github.com/TarekNajem04/Jeninnet.CQRS/tree/main/src/Jeninnet.CQRS.Transport.GooglePubSub) |
| `Jeninnet.CQRS.Transport.Grpc` | gRPC transport for the Jeninnet CQRS pipeline with unary send/publish and server-streaming subscriptions. | [Docs](packages/jeninnet-cqrs-transport-grpc.md) · [Source](https://github.com/TarekNajem04/Jeninnet.CQRS/tree/main/src/Jeninnet.CQRS.Transport.Grpc) |
| `Jeninnet.CQRS.Transport.Http` | Outbound HTTP POST transport for the Jeninnet CQRS pipeline. | [Docs](packages/jeninnet-cqrs-transport-http.md) · [Source](https://github.com/TarekNajem04/Jeninnet.CQRS/tree/main/src/Jeninnet.CQRS.Transport.Http) |
| `Jeninnet.CQRS.Transport.Kafka` | Kafka transport for the Jeninnet CQRS pipeline. | [Docs](packages/jeninnet-cqrs-transport-kafka.md) · [Source](https://github.com/TarekNajem04/Jeninnet.CQRS/tree/main/src/Jeninnet.CQRS.Transport.Kafka) |
| `Jeninnet.CQRS.Transport.Mqtt` | MQTT transport for the Jeninnet CQRS pipeline. | [Docs](packages/jeninnet-cqrs-transport-mqtt.md) · [Source](https://github.com/TarekNajem04/Jeninnet.CQRS/tree/main/src/Jeninnet.CQRS.Transport.Mqtt) |
| `Jeninnet.CQRS.Transport.Nats` | NATS JetStream transport for the Jeninnet CQRS pipeline. | [Docs](packages/jeninnet-cqrs-transport-nats.md) · [Source](https://github.com/TarekNajem04/Jeninnet.CQRS/tree/main/src/Jeninnet.CQRS.Transport.Nats) |
| `Jeninnet.CQRS.Transport.RabbitMq` | RabbitMQ transport for the Jeninnet CQRS pipeline. | [Docs](packages/jeninnet-cqrs-transport-rabbitmq.md) · [Source](https://github.com/TarekNajem04/Jeninnet.CQRS/tree/main/src/Jeninnet.CQRS.Transport.RabbitMq) |
| `Jeninnet.CQRS.Transport.Redis` | Redis Streams transport for the Jeninnet CQRS pipeline with consumer groups and pending-entry recovery. | [Docs](packages/jeninnet-cqrs-transport-redis.md) · [Source](https://github.com/TarekNajem04/Jeninnet.CQRS/tree/main/src/Jeninnet.CQRS.Transport.Redis) |
| `Jeninnet.CQRS.Transport.SignalR` | SignalR transport for the Jeninnet CQRS pipeline with automatic reconnection. | [Docs](packages/jeninnet-cqrs-transport-signalr.md) · [Source](https://github.com/TarekNajem04/Jeninnet.CQRS/tree/main/src/Jeninnet.CQRS.Transport.SignalR) |
| `Jeninnet.CQRS.Validation` | CQRS pipeline integration for the Jeninnet validation engine. | [Docs](packages/jeninnet-cqrs-validation.md) · [Source](https://github.com/TarekNajem04/Jeninnet.CQRS/tree/main/src/Jeninnet.CQRS.Validation) |

## Target framework reach

| Reach | Packages | Reason |
|---|---:|---|
| `netstandard2.0` | 2 | Analyzer/generator assets loaded by Roslyn hosts. |
| `netstandard2.0;net10.0;net11.0` | 15 | Portable contracts/runtime packages whose dependencies support `netstandard2.0`. |
| `net462;netstandard2.0;net10.0;net11.0` | 8 | Dispatch/observability/durability surface characterized for .NET Framework 4.6.2 (ADR-0006). |
| `net10.0` | 1 | Developer CLI tool; not a runtime library. |
| `net10.0;net11.0` | 10 | Framework/dependency floor (ASP.NET Core, FluentValidation, SignalR, gRPC, validation/result adapters, or EF Core package floor per ADR-0004). |

Non-packable source-only projects (for example polyfills) are intentionally excluded.

## Notes

- Target frameworks and package dependencies are listed on each package page.
- Framework-specific constraints are documented on affected package pages and ADRs.
- For migration/compatibility decisions, see the [ADR registry](adr/README.md).
