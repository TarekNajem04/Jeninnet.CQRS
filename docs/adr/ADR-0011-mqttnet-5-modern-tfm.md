# ADR-0011 — MQTT 5 is the primary transport; MQTTnet 4 stays frozen

**Status:** Accepted · **Date:** 2026-12-11 · **Supersedes:** ADR-0011 (2026-11-19)

## Context

`Jeninnet.CQRS.Transport.Mqtt` originally targeted `netstandard2.0;net10.0;net11.0` on
MQTTnet 4.3.7 so legacy .NET producers kept an MQTT asset. MQTTnet 5 is the actively developed
line: it adds MQTT 5 protocol support and receives feature work, while 4.x receives hotfixes only.
MQTTnet 5.2 ships `net8.0`/`net10.0` assets and has no `netstandard2.0` asset.

The CQRS support matrix is `net10.0` + `net11.0`, with `netstandard2.0`/`net462` as a frozen
portable/dispatch surface. Adding a `net8.0` MQTT asset would also require a `net8.0` CQRS core
asset; the core does not target `net8.0`, and .NET 8 left support in November 2026.

Most CQRS adopters on `netstandard2.0`/`net462` use another CQRS stack today; the target for this
transport is new .NET 10/11 applications. Keeping a co-equal legacy implementation would duplicate
the transport, tests, and documentation indefinitely.

## Decision

1. `Jeninnet.CQRS.Transport.Mqtt` targets **`net10.0;net11.0`** and uses **MQTTnet 5.2.0.1603**.
2. The core `Jeninnet.CQRS` package keeps `net462;netstandard2.0;net10.0;net11.0`; only the MQTT
   transport drops the legacy reach.
3. The last published package version that carried the `netstandard2.0` MQTT asset
   (`1.0.0-preview.2`, MQTTnet 4.3.7) stays on NuGet and is **frozen**. It receives no new
   features. Existing adopters can pin it and keep working; no removal of already-published
   versions is implied.
4. A `Jeninnet.CQRS.Transport.Mqtt.Legacy` package (MQTTnet 4.3.7, maintenance-only) is **not
   created now**. It is considered only when several independent users request legacy support.
5. The primary package exposes the MQTT 5 protocol path. Unsupported legacy behavior is not
   emulated or silently ignored; a future legacy package must fail fast for features it cannot
   provide.

## Consequences

- **Breaking TFM change:** adopters using the MQTT transport on `netstandard2.0`/`net462` must stay
  on the frozen preview package or implement a custom `IMessageTransport`.
- Modern hosts get the maintained MQTTnet line, MQTT 5 features, and future security fixes.
- One transport implementation, one test matrix, and one documentation path remain.
- The test project uses the separate `MQTTnet.Server` package for its in-process loopback broker.

## Legacy policy

- Frozen package: `1.0.0-preview.2`, the last published MQTT transport built on MQTTnet 4.3.7
  with the `netstandard2.0` asset.
- No new features, no new protocol work, and no new TFM combinations on the frozen line.
- If several users need it, add `Jeninnet.CQRS.Transport.Mqtt.Legacy` with:
  - `netstandard2.0` (and `net462` only if the dependency graph supports it);
  - MQTTnet 4.3.7;
  - maintenance-only status and a published sunset date.
- Security fixes are evaluated case by case; a 4.x-only vulnerability can trigger the legacy
  package earlier.

## Revisit trigger

Revisit this ADR if:

- several independent adopters request MQTT on `netstandard2.0`/`net462`;
- MQTTnet 4.3.7 receives a security fix that cannot be consumed by the frozen package;
- the CQRS support matrix adds a `net8.0` core asset (not planned; .NET 8 is out of support);
- MQTTnet 5 changes its supported frameworks or API surface.

Target review date: **2027-06-30**.
