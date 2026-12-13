# What changed in 1.0.0-preview.3

This page summarizes the visible changes for users upgrading from `1.0.0-preview.2`.

> `1.0.0-preview.3` is in release preparation. The latest published package line is
> `1.0.0-preview.2`; see the [preview.3 release notes](../releases/v1.0.0-preview.3.md) for the
> publication status.

## Summary

- **MQTTnet 5:** the MQTT transport now targets `net10.0;net11.0` and uses MQTTnet `5.2.0.1603`.
  The last `netstandard2.0` MQTT package (`1.0.0-preview.2`, MQTTnet 4.3.7) is frozen.
- **Validation preview.5:** all `Jeninnet.Validation.*` packages are pinned to
  `1.0.0-preview.5`. The OpenAPI transformer projects supported per-member constraints; JSON Schema
  remains the authoritative full contract.
- **Outbox conformance:** the in-memory and EF Core stores run one shared behavioral suite covering
  leases, retries, versioning, and concurrent claims.
- **Test infrastructure:** shared `MSTestSettings`, global usings, and `Jeninnet.Assertions` across
  the test projects; environment skips preserve MSTest inconclusive semantics.
- **Quality gates:** SonarCloud coverage and duplication targets, full build/test/format/docs/pack
  gates, and the MQTT, Validation, EF, transport, CLI, MCP, encryption, and sample suites.
- **Samples/docs:** the MovieManagement Blazor sample, the validation showcase, package READMEs,
  transport guides, ADRs, and the changelog are aligned with the current package surface.
- **Dependency refresh:** AWSSDK, MessagePack, Google.Protobuf, Jeninnet.Assertions, and
  Microsoft.Bcl.Cryptography updates; EF Core stays on the framework-specific `10.0.16`/`11.0.1`
  split.
- **GitHub Actions:** every action is on its current release; CodeQL is pinned to `v4.39.6` with
  the repository default setup disabled.

## Upgrade notes

- **MQTT on `netstandard2.0`/`net462`:** pin `Jeninnet.CQRS.Transport.Mqtt` `1.0.0-preview.2` or
  implement a custom `IMessageTransport`. Preview.3 targets `net10.0;net11.0` only.
- **Validation:** update every `Jeninnet.Validation.*` package to `1.0.0-preview.5` together.
- **EF Core:** `net10.0` stays on EF Core `10.0.16`; `net11.0` uses `11.0.1`.
- **Result adapters:** choose the adapter that matches the handler response type; do not mix
  failure strategies in one host.

## Details

- [Preview.3 release notes](../releases/v1.0.0-preview.3.md)
- [Validation guide](validation.md)
- [Outbox and inbox](outbox-inbox.md)
- [Transports](transports.md)
- [Supported frameworks](../packages.md)
- [Changelog](https://github.com/TarekNajem04/Jeninnet.CQRS/blob/main/CHANGELOG.md)
- [Migrations](https://github.com/TarekNajem04/Jeninnet.CQRS/blob/main/MIGRATIONS.md)
- [Preview.2 changes](https://github.com/TarekNajem04/Jeninnet.CQRS/blob/main/docs/releases/v1.0.0-preview.2.md)
