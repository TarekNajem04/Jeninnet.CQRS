# Legacy framework support

## Why it exists

Many .NET shops still run Windows services on .NET Framework 4.6.2 or ship libraries that must stay
`netstandard2.0`. The core dispatch and durability surface is tested on both, not just declared in
package metadata.

## Certified matrix

| Surface | `net462` | `netstandard2.0` | Notes |
|---|---:|---:|---|
| `Jeninnet.CQRS` core dispatch | ✅ | ✅ | commands, queries, notifications, pipeline |
| Caching | ✅ | ✅ | in-memory and distributed abstractions |
| Idempotency | ✅ | ✅ | in-memory store |
| Resilience | ✅ | ✅ | retry, circuit breaker, rate limiting |
| Diagnostics | ✅ | ✅ | Activity/Meter |
| Health checks | ✅ | ✅ | Microsoft.Extensions.Diagnostics.HealthChecks |
| Testing kit | ✅ | ✅ | recording broker, assertions, harness |
| Sagas | ✅ | ✅ | state machine and in-memory store |
| Claim-check providers | ❌ | ✅ | file/Azure Blob/AWS S3 |
| Broker transports | ❌ | ✅ | RabbitMQ, Kafka, Azure Service Bus, AWS, HTTP, MQTT |
| SignalR transport | ❌ | ❌ | modern TFMs only (ADR-0010) |
| MessagePack / Newtonsoft.Json | ❌ | ✅ | format packages |
| Validation / result adapters | ❌ | ❌ | modern TFMs only (ADR-0001/0002) |
| FluentValidation bridge | ❌ | ❌ | modern TFMs only (ADR-0003) |
| Payload encryption | ❌ | ❌ | `net10`/`net11` only (platform AES-GCM) |
| EF Core stores | ❌ | ❌ | `net10`/`net11` only (ADR-0004) |
| ASP.NET Core endpoints | ❌ | ❌ | modern TFMs only (ADR-0005) |
| CLI / dev host | ❌ | ❌ | developer tooling targets net10.0/net11.0 |

## How it is certified

```powershell
pwsh scripts/maintenance/check-legacy-consumer.ps1
```

The script:

1. Packs `Jeninnet.CQRS` and `Jeninnet.CQRS.Contracts` into a temporary local feed.
2. Creates a `netstandard2.0` class library that references the package, restores it, and builds.
3. Creates a `net462` console that dispatches one command through the package and runs it.
4. Fails when either consumer fails.

The existing `Jeninnet.CQRS.Sample.NetFramework` remains the source-level smoke; the consumer script
is the package-install proof. The `legacy-consumer` CI job runs on Windows.

## MSBuild TFM conditions

The repository uses conditions in three deliberate layers:

- `TargetFrameworks` selects the supported TFMs.
- `Directory.Packages.props` carries conditional `PackageVersion` items when the same package has
  different versions per TFM (EF Core is the current example). This is the preferred place for a
  version split: `PackageReference` items stay versionless under central package management.
- Project `ItemGroup` conditions add packages or source files that exist only for some TFMs (the
  `netstandard2.0`/`net462` shims are the current example).

Use the exact TFM (`net11.0`, not `net11`). `TargetFramework` is empty in the outer multi-targeting
build; conditions are evaluated in the inner build. For code, prefer `#if NET11_0_OR_GREATER` over
a project condition. A condition selects package or compile inputs, not API compatibility: when two
package majors have different APIs (MQTTnet 4 vs 5), a condition alone is not enough; the source must
also be ported or split.

## Limits

- `net462` is Windows-only; the script skips the executable on non-Windows hosts.
- Hosting, EF Core, validation, ASP.NET Core, and SignalR are outside the `net462` surface.
- Packages that depend on modern frameworks remain modern-only by ADR; do not force them down.
- The MQTT transport is modern-only since `1.0.0-preview.3`
  ([ADR-0011](../adr/ADR-0011-mqttnet-5-modern-tfm.md)); `netstandard2.0`/`net462` consumers pin
  `1.0.0-preview.2` or implement a custom `IMessageTransport`.
- The package feed is local to the test run; no public package is published by this check.

## Links

- [ADR-0006](../adr/ADR-0006-net462-dispatch-boundary.md)
- [Package target-framework reach](../packages.md)
- [net462 sample](https://github.com/TarekNajem04/Jeninnet.CQRS/tree/main/samples/Jeninnet.CQRS.Sample.NetFramework)
