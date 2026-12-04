# Jeninnet.CQRS.Polyfills

`Jeninnet.CQRS.Polyfills` is an internal, source-linked compatibility project. It exists so
packable Jeninnet.CQRS projects can keep one codebase while targeting both modern frameworks and
compatibility targets such as `netstandard2.0` and `net462`.

This project is not a product package and not a runtime dependency that consumers install
separately. Its source files are linked into consuming projects at build time, which keeps the
public package surface consistent without forcing every consumer to take an extra dependency.

## Purpose

The .NET base class library does not expose the same APIs on every target framework supported by
this repository. When a small BCL/runtime type or helper is missing on an older target, a polyfill
can provide the missing shape locally so the real feature code stays readable and explicit.

The goal is narrow compatibility, not abstraction for its own sake. A polyfill is added only when
it removes framework noise from production code and can be kept behaviorally close to the platform
API it stands in for.

## What This Project Contains

- Guard helpers used by source-linked projects (`Guard.NotNull`, string guards, and similar
  argument validation helpers).
- Compatibility shims for runtime/BCL types that are not available on older targets, such as
  `TimeProvider` and locking helpers where needed.
- Small attribute/support types required for nullable annotations, caller metadata, or compiler
  features on down-level targets.
- Supporting package references required by those shims on `netstandard2.0` (for example
  `Microsoft.Bcl.AsyncInterfaces`, `System.Memory`, and `System.Threading.Tasks.Extensions`).

## What This Project Does Not Contain

- No CQRS domain model, handlers, transports, stores, or pipeline behavior.
- No public API intended for package consumers.
- No fallback business logic. If a feature needs domain behavior, that behavior belongs in the
  owning product package.
- No broad "utility" layer. Helpers here must justify their existence by a concrete
  cross-target-framework need.

## When To Use It

Use this project when you are maintaining a packable project that must compile on an older target
framework and the missing piece is a small platform shape.

Before adding a new polyfill:

1. Confirm the missing API is truly required by supported target frameworks.
2. Prefer the real BCL API on frameworks that already provide it (`#if` by target framework where
   appropriate).
3. Keep the shim private/internal and source-linked; do not turn it into a public compatibility
   package unless there is a deliberate product decision.
4. Add or update tests in the consuming/runtime test projects so the compatibility path is
   exercised.

## How It Is Consumed

The project is configured as non-packable (`IsPackable=false`) and targets `netstandard2.0` for
compilation of the shim source itself. Consuming projects include the relevant source files through
build configuration (source linking/compile includes), so the compiled package contains the needed
compatibility code without exposing this project as a package reference.

## Relationships

- Used by packable projects that share code across modern and legacy target frameworks.
- Complements target-framework-specific package assets (for example `netstandard2.0`, `net462`,
  `net10.0`, `net11.0`) defined by the repository build rules.
- Works together with central build configuration in `Directory.Build.props` and
  `Directory.Packages.props`.

## Quality Notes

- Keep every shim small, obvious, and easy to delete.
- Match platform behavior where feasible; do not invent surprising semantics.
- When a target framework is removed or a platform API becomes universally available, remove the
  corresponding polyfill.
- Changes here can affect many packages because the source is linked widely; validate with a full
  Release build.
