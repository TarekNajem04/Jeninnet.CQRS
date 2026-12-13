# Jeninnet.CQRS Documentation

**Current line:** `1.0.0-preview.3` in release preparation; latest published preview is `1.0.0-preview.2` (2026-12-09).

Jeninnet.CQRS is a CQRS framework for .NET. It provides explicit command/query/notification
dispatch, pipeline behaviors, durable messaging primitives, transports, sagas, validation/result
integration, observability, and testing tools.

## Start here

1. Read [Getting started](guides/getting-started.md) to build the first command/query flow.
2. Read [Concepts](guides/concepts.md) to understand the runtime model.
3. Coming from MediatR, MassTransit, NServiceBus, Rebus, or CAP? Use the
   [MediatR and MassTransit guide](guides/migration-mediatr-masstransit.md) or the
   [NServiceBus, Rebus, and CAP guide](guides/migration-nservicebus-rebus-cap.md).
4. See the [Jeninnet family sample](guides/family-sample.md) for Assertions, Validation,
   Localization, FileQuery, and CQRS together.
5. Use the [Package index](packages.md) to pick the exact package you need.
6. Use the [API reference](xref:Jeninnet.CQRS) for member-level details.
7. Check [Troubleshooting](guides/troubleshooting.md) when behavior is not what you expect.

## Package map

- Core runtime: `Jeninnet.CQRS`, `Jeninnet.CQRS.Contracts`, `Jeninnet.CQRS.Generators`, `Jeninnet.CQRS.Analyzers`.
- Pipeline/features: validation, caching, resilience, idempotency, diagnostics, health checks, ASP.NET Core, testing, payload encryption.
- Durability: EF Core stores, outbox/dead-letter/request inbox/scheduler/jobs/sagas.
- Integrations: transports, serializers, claim-check providers, result adapters.

See the full [package catalogue](packages.md) (41 packages).

## Task guides

- [Create a feature in one command](guides/scaffolding.md)
- [Validation](guides/validation.md)
- [Outbox and inbox](guides/outbox-inbox.md)
- [Deferred and scheduled delivery](guides/deferred-scheduling.md)
- [Dead letters](guides/dead-letters.md)
- [Sagas](guides/sagas.md)
- [Transports](guides/transports.md)
- [Testing](guides/testing.md)
- [Operations dashboard and runbooks](guides/operations.md)
- [Troubleshooting](guides/troubleshooting.md)

## References

- [Repository README](https://github.com/TarekNajem04/Jeninnet.CQRS#readme)
- [Architecture decisions](adr/README.md)
- [Release notes](releases/v1.0.0-preview.3.md)
- [XML documentation policy](XML-DOCS.md)
