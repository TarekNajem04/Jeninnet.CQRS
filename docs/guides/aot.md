# AOT and Trimming

## Problem

NativeAOT/trimming can break reflection-based discovery and serialization paths. A clean publish is
the proof; annotations alone are not.

## Certified path

The AOT smoke uses:

- `Jeninnet.CQRS.Generators` source-generated handler registration (`AddCqrs()`).
- A source-generated `JsonSerializerContext` for every durable payload.
- The generated `IDeferredEnvelopeFactory` for replay; no `Type.GetType` or `Activator`.
- In-memory outbox and dead-letter stores for the durability smoke.
- `PublishAot` + `PublishTrimmed` + `TreatWarningsAsErrors` in the sample project.

```powershell
dotnet publish samples/Jeninnet.CQRS.Sample.AotSmoke/Jeninnet.CQRS.Sample.AotSmoke.csproj `
  -c Release -f net11.0 -r win-x64
```

The per-transport probe is separate: `samples/Jeninnet.CQRS.Sample.AotTransportProbe` selects one
provider at build time. The matrix below records the exact status and evidence command for every
first-party transport.


Run all three modes:

```powershell
./Jeninnet.CQRS.Sample.AotSmoke
./Jeninnet.CQRS.Sample.AotSmoke durability
./Jeninnet.CQRS.Sample.AotSmoke stage ./deferred.jsonl
./Jeninnet.CQRS.Sample.AotSmoke replay ./deferred.jsonl
```

Expected durability output:

```text
outbox=1 dead=1
```

## Supported matrix

| Path | AOT/trimming status | Notes |
|---|---|---|
| Source-generated handler registration | ✅ Certified | `AddCqrs()` |
| In-process dispatch | ✅ Certified | smoke default mode |
| Deferred stage/replay | ✅ Certified | source-generated serializer + envelope factory |
| Outbox stage/list/complete | ✅ Certified | in-memory store in the smoke |
| Dead-letter record/list/remove | ✅ Certified | in-memory store in the smoke |
| HTTP/JSON error mapping | ✅ Certified | endpoint sample |
| Source-generated endpoint metadata | ⚠️ Not yet in the smoke | generated mapping is reflection-free; TestServer proof only |
| Operations dashboard (`MapCqrsAdminDashboard`) | ⚠️ Not certified | runtime JSON serialization of admin read models, saga timeline, and saga action results |
| Saga timeline observer/store | ⚠️ Not yet in the smoke | reflection-free, but not exercised by the AOT sample |
| Saga runtime and durable effects | ⚠️ Not certified | stored effect types are rebuilt at runtime and open generic broker/deferred methods are closed by reflection |
| Scheduler leader election | ⚠️ Not yet in the smoke | reflection-free; the EF leader row follows the EF Core boundary |
| Message schema generation | ⚠️ Tooling only | reflection-based CLI/build step; no runtime dependency |
| Reflection registration (`AddCqrsByReflection`) | ⚠️ Not certified | reflection and dynamic generic construction |
| `Jeninnet.Validation.AspNetCore` | ⚠️ Reflection-dependent | documented by the package; no AOT claim |
| Validation descriptor export (JSON Schema/client rules) | ⚠️ Not yet in the smoke | descriptors are authored/generated; projection is reflection-free |
| W3C trace-context headers and durable `TraceContext` | ⚠️ Not yet in the smoke | core capture/inject/encode is reflection-free; `AddCqrsDiagnostics()` adds the consumer span |
| Payload encryption (`Jeninnet.CQRS.Encryption`) | ✅ Certified | AES-GCM + source-generated JSON round-trip in the smoke (`encryption=ok`) |
| Third-party transports/serializers | ⚠️ Verify individually | package-specific; no blanket claim |

## Transport and store matrix

Status meanings:

- **Certified** — native AOT publish and run are clean for the representative probe.
- **Trim-clean** — `PublishTrimmed` is clean; native AOT is not claimed for that provider.
- **Documented exception** — the probe emits known trim/AOT warnings; the row names the owner and
  evidence command. This is an honest boundary, not a blanket AOT claim.
- **Outside claim** — the provider or store is deliberately outside the AOT claim.

| Transport | Package | Status | Evidence | Owner |
|---|---|---|---|---|
| In-memory | `Jeninnet.CQRS` | Certified | `pwsh ./scripts/aot/publish-transport-probe.ps1 -Transport INMEMORY -Aot -Run` | `06-Platform` |
| HTTP | `Jeninnet.CQRS.Transport.Http` | Certified | `pwsh ./scripts/aot/publish-transport-probe.ps1 -Transport HTTP -Aot -Run` | `06-Platform` |
| NATS JetStream | `Jeninnet.CQRS.Transport.Nats` | Certified | `pwsh ./scripts/aot/publish-transport-probe.ps1 -Transport NATS -Aot -Run` | `06-Platform` |
| Kafka | `Jeninnet.CQRS.Transport.Kafka` | Trim-clean | `pwsh ./scripts/aot/publish-transport-probe.ps1 -Transport KAFKA` | `06-Platform` |
| AWS SQS/SNS | `Jeninnet.CQRS.Transport.Aws` | Trim-clean | `pwsh ./scripts/aot/publish-transport-probe.ps1 -Transport AWS` | `06-Platform` |
| Azure Service Bus | `Jeninnet.CQRS.Transport.AzureServiceBus` | Trim-clean | `pwsh ./scripts/aot/publish-transport-probe.ps1 -Transport AZURESERVICEBUS` | `06-Platform` |
| Google Pub/Sub | `Jeninnet.CQRS.Transport.GooglePubSub` | Trim-clean | `pwsh ./scripts/aot/publish-transport-probe.ps1 -Transport GOOGLEPUBSUB` | `06-Platform` |
| gRPC | `Jeninnet.CQRS.Transport.Grpc` | Trim-clean | `pwsh ./scripts/aot/publish-transport-probe.ps1 -Transport GRPC` | `06-Platform` |
| Redis Streams | `Jeninnet.CQRS.Transport.Redis` | Trim-clean | `pwsh ./scripts/aot/publish-transport-probe.ps1 -Transport REDIS` | `06-Platform` |
| SignalR | `Jeninnet.CQRS.Transport.SignalR` | Trim-clean | `pwsh ./scripts/aot/publish-transport-probe.ps1 -Transport SIGNALR` | `06-Platform` |
| RabbitMQ | `Jeninnet.CQRS.Transport.RabbitMq` | Documented exception | `pwsh ./scripts/aot/publish-transport-probe.ps1 -Transport RABBITMQ -AllowWarnings` | `06-Platform` |
| MQTT | `Jeninnet.CQRS.Transport.Mqtt` | Documented exception | `pwsh ./scripts/aot/publish-transport-probe.ps1 -Transport MQTT -AllowWarnings` | `06-Platform` |
| SQL Server | `Jeninnet.CQRS.Transport.SqlServer` | Outside claim | Provider SDK (`Microsoft.Data.SqlClient`); no native publish in this gate | `04-Transports` |
| PostgreSQL | `Jeninnet.CQRS.Transport.PostgreSql` | Outside claim | Provider SDK (`Npgsql`); no native publish in this gate | `04-Transports` |
| Azure Storage Queues | `Jeninnet.CQRS.Transport.AzureStorageQueues` | Outside claim | Provider SDK (`Azure.Storage.Queues`); no native publish in this gate | `04-Transports` |
| MCP operations server | `Jeninnet.CQRS.Mcp` | Outside claim | MCP SDK and JSON schema generation use reflection; local read-only server only | `06-Operations` |
| EF Core stores | `Jeninnet.CQRS.Idempotency.EntityFrameworkCore` | Outside claim | `ADR-0004; use compiled models, no native publish in this gate` | `05-Durability` |

The probe registers one transport and builds the provider; it never connects to a broker. A
`Certified` row is evidence for the client graph and a clean native publish, not a promise that a
vendor service, broker, or endpoint is AOT-ready.

The RabbitMQ and MQTT probes already use a source-generated `IMessageSerializer`; the remaining
warnings are rooted by the core default serializer registration and the receive pipeline's runtime
type resolution. MQTT additionally resolves the incoming message type inside its consume loop.
Avoid endpoint filters where those paths matter; the matrix remains a documented exception until
the core graph is reflection-free. See `scripts/aot/README.md` for the commands and status rules.

## Limits and notes

- EF Core change tracking and model building remain reflection-based unless compiled models are
  used.
- Newtonsoft.Json and MessagePack are not automatically trim-safe; use their AOT guidance.
- The AOT smoke proves the generated dispatch and JSON durability paths; the transport probe proves the selected client graph. Neither proves a vendor service or remote endpoint.
- Validation descriptor projection (`ValidationSchemaWriter`, `ClientRulesWriter`) serializes the
  supplied descriptor graph and does not discover validators at runtime. The ASP.NET Core
  validation filter and `Jeninnet.Validation.OpenApi` `1.0.0-preview.5` transformer (which now
  projects supported per-member constraints) remain reflection-dependent and outside the AOT
  claim.
- Message schema generation is a reflection-based build-time tool and is not part of the AOT
  runtime path.
- A new reflection-based path must add an ADR or be annotated with a written justification.

## Links

- [Generators](../packages/jeninnet-cqrs-generators.md)
- [AOT smoke sample](https://github.com/TarekNajem04/Jeninnet.CQRS/tree/main/samples/Jeninnet.CQRS.Sample.AotSmoke)
- [AOT transport probe](https://github.com/TarekNajem04/Jeninnet.CQRS/tree/main/samples/Jeninnet.CQRS.Sample.AotTransportProbe)
- [AOT probe scripts](https://github.com/TarekNajem04/Jeninnet.CQRS/tree/main/scripts/aot)
- [ADR-0004](../adr/ADR-0004-efcore-netstandard2.md)
