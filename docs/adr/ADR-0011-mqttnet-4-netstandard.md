# ADR-0011 — MQTT stays on MQTTnet 4.3 for netstandard2.0 reach

**Status:** Accepted · **Date:** 2026-11-19

## Context

`CQRS-67` adds `Jeninnet.CQRS.Transport.Mqtt`. MQTTnet 5.2 targets `net8.0`/`net10.0` only;
MQTTnet 4.3.7 ships a dependency-free `netstandard2.0` asset and supports MQTT 3.1.1 and 5.

The other broker adapters (`RabbitMq`, `Kafka`, `AzureServiceBus`, `Aws`) all carry a
`netstandard2.0` asset, and the constitution requires broad TFM reach without an ADR-backed
exception.

## Decision

Use MQTTnet 4.3.7.1207 and target `netstandard2.0`/`net10.0`/`net11.0`. The adapter sets MQTT 5
as the protocol because envelope metadata travels in user properties. MQTT 3.1.1-specific
metadata behavior is out of scope; a caller that overrides the protocol through
`ConfigureClient` accepts topic-only routing and loses the user-property metadata.

## Consequences

- Legacy .NET producers can reference the MQTT transport.
- The package carries a stable, widely deployed MQTTnet major version instead of the newest one.
- MQTT 5 features used by the adapter (user properties, content type) are available on all TFMs.
- Security fixes in MQTTnet 5 cannot be consumed until the package is retargeted or a separate
  modern-only asset is added.

## Dependency pin (2026-12-11)

- **MQTTnet 4.3.7.1207** is the latest 4.x release and the latest release with a
  `netstandard2.0` asset. It remains the pin for the `netstandard2.0;net10.0;net11.0` MQTT
  transport.
- **MQTTnet 5.2.0.1603** ships `lib/net8.0` and `lib/net10.0` only. It cannot be consumed by the
  `netstandard2.0` leg.
- Options: (A) drop `netstandard2.0` from the MQTT transport, retarget it to `net10.0;net11.0`,
  port the adapter to the 5.x API, and amend this ADR; (B) ship two MQTT implementations (v4 for
  netstandard2.0, v5 for modern TFMs) — rejected because it duplicates transport logic; (C) keep
  4.3.7 until MQTTnet ships a `netstandard2.0` 5.x asset.
- Decision for `1.0.0-preview.3`: **C** — keep 4.3.7. `CQRS-159` owns the option-A decision and
  implementation if the support matrix drops the `netstandard2.0` MQTT asset.

## Revisit trigger

Revisit if MQTTnet 5 regains a `netstandard2.0` asset, if security guidance requires a 5.x-only
fix, or when a modern-only MQTT package can be shipped without breaking the current support
matrix. Target review date: **2027-03-31**.
