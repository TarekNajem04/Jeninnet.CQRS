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
| Operations dashboard (`MapCqrsAdminDashboard`) | ⚠️ Not certified | runtime JSON serialization of admin read models, including the saga timeline |
| Saga timeline observer/store | ⚠️ Not yet in the smoke | reflection-free, but not exercised by the AOT sample |
| Scheduler leader election | ⚠️ Not yet in the smoke | reflection-free; the EF leader row follows the EF Core boundary |
| Message schema generation | ⚠️ Tooling only | reflection-based CLI/build step; no runtime dependency |
| NATS JetStream transport | ⚠️ Not yet in the smoke | NATS.Client.Core is AOT-friendly; the transport uses no reflection |
| Redis Streams transport | ⚠️ Not yet in the smoke | StackExchange.Redis is not AOT-certified; the transport itself is reflection-free |
| Google Pub/Sub transport | ⚠️ Not yet in the smoke | Google.Cloud.PubSub.V1 is not AOT-certified; the transport itself is reflection-free |
| gRPC transport | ⚠️ Not yet in the smoke | Protobuf contract is source-generated; the gRPC/HTTP/2 stack is not exercised by the smoke |
| Reflection registration (`AddCqrsByReflection`) | ⚠️ Not certified | reflection and dynamic generic construction |
| EF Core stores | ⚠️ Provider-dependent | follow EF Core compiled-model guidance; ADR-0004 |
| `Jeninnet.Validation.AspNetCore` | ⚠️ Reflection-dependent | documented by the package; no AOT claim |
| Validation descriptor export (JSON Schema/client rules) | ⚠️ Not yet in the smoke | descriptors are authored/generated; projection is reflection-free |
| W3C trace-context headers and durable `TraceContext` | ⚠️ Not yet in the smoke | core capture/inject/encode is reflection-free; `AddCqrsDiagnostics()` adds the consumer span |
| Third-party transports/serializers | ⚠️ Verify individually | package-specific; no blanket claim |

## Limits and notes

- EF Core change tracking and model building remain reflection-based unless compiled models are
  used.
- Newtonsoft.Json and MessagePack are not automatically trim-safe; use their AOT guidance.
- The AOT smoke proves the generated dispatch and JSON durability paths, not every transport.
- Validation descriptor projection (`ValidationSchemaWriter`, `ClientRulesWriter`) serializes the
  supplied descriptor graph and does not discover validators at runtime. The ASP.NET Core
  validation filter and OpenAPI transformer remain reflection-dependent.
- Message schema generation is a reflection-based build-time tool and is not part of the AOT
  runtime path.
- A new reflection-based path must add an ADR or be annotated with a written justification.

## Links

- [Generators](../packages/jeninnet-cqrs-generators.md)
- [AOT smoke sample](https://github.com/TarekNajem04/Jeninnet.CQRS/tree/main/samples/Jeninnet.CQRS.Sample.AotSmoke)
- [ADR-0004](../adr/ADR-0004-efcore-netstandard2.md)
