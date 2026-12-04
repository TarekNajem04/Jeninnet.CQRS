# Jeninnet.CQRS.ClaimCheck.Contracts

`Jeninnet.CQRS.ClaimCheck.Contracts` defines the shared behavioral contract for claim-check store
implementations. It is a test-contract project, not a runtime package.

## Purpose

Claim-check stores can be backed by different technologies (file system, Azure Blob, Amazon S3,
etc.), but the CQRS runtime expects the same observable behavior from all of them. This project
captures that shared expectation once so each provider test project can prove conformance without
copying test logic.

## What This Project Contains

- Reusable contract tests/helpers for `IClaimCheckStore` behavior.
- Scenarios that apply to every provider: storing payloads, retrieving payloads, handling missing
  values, metadata/content-type expectations, and cleanup semantics as defined by the contract.

The project is linked/consumed by provider-specific claim-check test projects.

## What This Project Does Not Contain

- No provider-specific infrastructure setup (LocalStack/Azurite/etc.).
- No production claim-check implementation.
- No standalone test execution entry point intended for end users.

## When To Change It

Change this project when a behavior is truly part of the shared claim-check contract. If a behavior
is specific to one provider (for example an AWS SDK limit detail), keep it in that provider's test
project.

When adding a new claim-check provider:

1. Add the provider implementation under `src/`.
2. Add a provider test project under `tests/`.
3. Reuse these contracts to prove baseline conformance.
4. Add provider-specific tests only for provider-specific behavior.

## Relationships

- Used by `tests/Jeninnet.CQRS.ClaimCheck.Tests` and future provider-specific claim-check tests.
- Mirrors the role of other shared test contract projects under `tests/shared/`.
- Protects the runtime's claim-check abstraction in `Jeninnet.CQRS`.

## Quality Notes

- Keep contract tests deterministic and provider-neutral.
- Name tests by behavior, not by storage technology.
- Avoid leaking provider SDK types into this project.
