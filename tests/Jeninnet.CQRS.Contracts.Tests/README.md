# Jeninnet.CQRS.Contracts.Tests

`Jeninnet.CQRS.Contracts.Tests` protects the `Jeninnet.CQRS.Contracts` package. This package is the
small, dependency-light contract surface that other projects and consumers rely on, so changes here
must be deliberate.

## Purpose

Contracts are expensive to break because they sit at module and package boundaries. This project
verifies that the contracts package remains stable, usable, and compatible with its supported
target frameworks.

## What This Project Covers

- Public contract types such as command/query/notification/message metadata shapes.
- Compilation and behavioral expectations for the contracts package.
- Compatibility across the package's supported target frameworks, including `netstandard2.0`.

## What This Project Does Not Cover

- Runtime broker behavior, DI registration, or pipeline execution.
- Transport/provider-specific message handling.
- Analyzer/generator behavior.

## How To Run

```powershell
dotnet test --project tests/Jeninnet.CQRS.Contracts.Tests/Jeninnet.CQRS.Contracts.Tests.csproj -c Release
```

## Relationships

- Test target: `src/Jeninnet.CQRS.Contracts`.
- This package is referenced by the core runtime and by consumers that want CQRS contracts without
  taking the full runtime.
- Changes in this project often have downstream impact across the whole solution.

## Quality Notes

- Treat contract changes as public API changes.
- Prefer additive changes; avoid renames/removals unless the versioning plan allows them.
- Keep tests focused on observable contract behavior, not implementation details.
