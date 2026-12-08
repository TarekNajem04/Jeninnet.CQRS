# What changed in 1.0.0-preview.2

This page summarizes the visible changes for users upgrading from 1.0.0-preview.1.

## Summary

- Maintenance preview: package/dependency updates and CI workflow refresh.
- Validation adapter packages aligned with Jeninnet.Validation/Jeninnet.Validation.Abstractions 1.0.0-preview.4.
- EF Core packages now multi-target 
et10.0;net11.0 with framework-specific EF Core versions.
- Documentation expanded into a package-by-package book structure (this docs site).
- Added a MediatR and MassTransit migration guide with a compiled sample and analyzer suggestions.
- Added a NServiceBus, Rebus, and CAP migration guide with concept maps, a licensing/saga/outbox/testing checklist, and compiled sample coverage.
- Extended migration analyzer coverage to NServiceBus, Rebus, and CAP with review-only diagnostics and lookalike protection.
- Added SQL Server, PostgreSQL, and Azure Storage Queues transports.
- Expanded benchmarks to outbox, EF idempotency, endpoint metadata, and a broker-gated RabbitMQ suite.
- Recorded ADR-0013: enterprise transports remain provider integration boundaries in the 1.x line.
- Recorded ADR-0014: Dapr pub/sub remains a sidecar and application integration boundary in the 1.x line.
- Recorded ADR-0015: handler authorization, TTL/priority, and multi-region remain host boundaries in the 1.x line.
- Added the optional read-only `Jeninnet.CQRS.Mcp` operations server for local operator and coding-agent inspection.
- Recorded ADR-0016: support remains community-only through GitHub issues and feature requests under MIT.
- Recorded ADR-0017 and ADR-0018: at-least-once delivery remains the guarantee, and event sourcing remains an integration boundary.
- Added the Jeninnet family sample for Assertions, Validation, Localization, FileQuery, and CQRS.

## Upgrade notes

- Pin the exact preview version (1.0.0-preview.2) for all Jeninnet.CQRS.* packages.
- If you use EF Core durable stores, review [ADR-0004](../adr/ADR-0004-efcore-netstandard2.md) and the package pages for target framework support.
- If you use validation/result adapters, confirm the adapter package matches your result type.

## Details

- [MediatR and MassTransit migration guide](migration-mediatr-masstransit.md)
- [NServiceBus, Rebus, and CAP migration guide](migration-nservicebus-rebus-cap.md)
- [Jeninnet family sample](family-sample.md)
- [Release notes](../releases/v1.0.0-preview.2.md)
- [Changelog](https://github.com/TarekNajem04/Jeninnet.CQRS/blob/main/CHANGELOG.md)
- [Package index](../packages.md)
