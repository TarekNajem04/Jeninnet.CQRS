# Jeninnet.CQRS.Sagas.Contracts

`Jeninnet.CQRS.Sagas.Contracts` contains shared contract tests for saga repository/store
implementations.

## Purpose

Saga persistence implementations may use different storage technologies, but the saga runtime needs
the same behavioral contract from all of them. This project defines that contract once.

## What This Project Contains

- Reusable contract tests for saga store/repository behavior.
- Behavioral expectations for saving, loading, correlating, and updating saga state as required by
  the shared abstraction.

This project is consumed by concrete saga persistence test projects.

## What This Project Does Not Contain

- No EF Core provider setup.
- No in-memory runtime orchestration tests.
- No runnable end-user sample.

## When To Change It

Change this project when a behavior is part of the shared saga persistence contract. Provider-
specific storage details belong in the concrete provider test project.

## Relationships

- Used by saga persistence tests (for example `Jeninnet.CQRS.Sagas.EntityFrameworkCore.Tests`).
- Protects the saga persistence abstraction in `src/Jeninnet.CQRS.Sagas`.
- Mirrors the shared transport/idempotency contract-test pattern used elsewhere in the repository.

## Quality Notes

- Keep assertions technology-neutral.
- Name scenarios after business/runtime behavior, not EF Core APIs.
- Add contract coverage before adding a new saga persistence provider.
