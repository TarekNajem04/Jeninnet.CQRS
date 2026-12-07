# Jeninnet.CQRS.Analyzers.Tests

`Jeninnet.CQRS.Analyzers.Tests` verifies the Roslyn analyzers shipped in
`Jeninnet.CQRS.Analyzers`. These tests are the safety net for compile-time guidance: they prove
that real misuse is reported and that valid handler code remains clean.

## Purpose

Analyzers are part of the product's public developer experience. A false positive creates noise and
erodes trust; a false negative lets broken usage reach runtime. This project exists to lock down
that contract.

## What This Project Covers

- Diagnostic reporting for invalid CQRS handler patterns (for example duplicate handlers, missing
  `CancellationToken` forwarding where the analyzer requires it, or handlers that violate the
  package's declared rules).
- Migration diagnostics for MediatR, MassTransit, NServiceBus, Rebus, and CAP symbols, and the
  MediatR code-fix paths that produce compiling command/query/notification flows.
- No-diagnostic cases for valid code, including lookalike namespaces that should not trigger a
  migration warning.
- Analyzer behavior against the handler contracts in `Jeninnet.CQRS`/`Jeninnet.CQRS.Contracts`.

The authoritative rule definitions live in `src/Jeninnet.CQRS.Analyzers/`; this project verifies
observable behavior.

## What This Project Does Not Cover

- Runtime dispatch, pipeline execution, or transport behavior.
- Generator output (covered by generator-related tests where applicable).

## How To Run

```powershell
dotnet test --project tests/Jeninnet.CQRS.Analyzers.Tests/Jeninnet.CQRS.Analyzers.Tests.csproj -c Release
```

From the repository root, you can also run the full solution tests:

```powershell
dotnet test Jeninnet.CQRS.slnx -c Release
```

## Relationships

- Test target: `src/Jeninnet.CQRS.Analyzers`.
- Uses the shared test infrastructure conventions in `tests/Directory.Build.props`.
- Complements runtime tests: analyzers prevent misuse early; runtime tests verify behavior when code
  compiles.

## Quality Notes

- Add a failing test before changing analyzer behavior.
- Every new diagnostic or changed message needs both a positive case (reported) and a negative case
  (not reported).
- Keep tests readable as specifications: the test name should describe the misuse or valid pattern.
