# ADR-0012 — Cross-product samples stay hybrid until two showcases ship

**Status:** Accepted · **Date:** 2026-12-05 · **Scope:** post-1.0 / 1.1.0 planning

## Context

`CQRS-100` added the deep Validation × CQRS showcase in the CQRS repository, and `CQRS-103`
cross-linked it from the Validation docs without adding a CQRS dependency to Validation. The
family is expected to add more cross-product scenarios (Localization, Assertions, FileQuery,
FontAwesome), and copying every combination into every repository does not scale.

The decision must keep each library repository buildable on its own, avoid N×M sample
duplication, and prevent a shared sample from silently testing local project references instead
of released packages.

## Options

| Option | Benefits | Costs / risks |
|---|---|---|
| 1. Keep all examples in their owning repositories | Each repository is self-contained; samples match that library's release cadence | Cross-product combinations get duplicated; version skew grows with each sibling |
| 2. One `Jeninnet.Samples` repository for all examples | One discoverable place; combinations are not duplicated | Every library release must coordinate a sample bump; CI depends on released packages; focused lessons move away from their libraries |
| 3. Hybrid: focused examples in owning repositories; cross-product showcases in `Jeninnet.Samples` | Keeps the local learning path while avoiding duplication for combinations | Two locations to document; shared repo still needs a version bump process |

## Decision

Adopt **option 3 (hybrid)**. Focused samples remain in their owning repository; cross-product
showcases move to `Jeninnet.Samples` only when there are at least two shipped cross-product
showcases to justify the separate repository.

Until that trigger, the Validation × CQRS showcase remains in
`Jeninnet.CQRS/samples/Jeninnet.CQRS.Sample.ValidationShowcase`, and the Validation repository
links to it rather than copying it. No sample moves without a separate approved implementation
task.

## Version-pin policy

- Shared samples reference **released NuGet packages only**.
- No `ProjectReference`, local feed, floating version, or `*` version.
- One coordinated package bump per family release; the sample records the exact preview or stable
  version in its README.
- A sample that cannot restore from the public feed is not a valid shared sample.

## CI ownership and release gate

- `Jeninnet.Samples` is owned by the family documentation maintainers.
- Its build runs nightly and on sample changes.
- It is **not** a release gate for library packages in the first iteration; a sample failure must
  not block a library release when the library's own gates pass.
- Promoting it to a release gate requires a separate decision after the sample has built
  successfully against two consecutive family releases.

## Consequences

- The current Validation × CQRS sample stays in CQRS.
- Adding a second cross-product showcase is the trigger to create `Jeninnet.Samples`.
- Focused per-library samples remain the first stop for new users.
- The family gains a single place for combinations without coupling library releases to a sample
  repository.

## Revisit trigger

Revisit when **two cross-product showcases** have shipped, or by **2027-03-31**, whichever is
earlier. Re-evaluate the number of combinations, version-skew incidents, CI cost, and whether the
shared repository can build from released packages alone.

## References

- `CQRS-100` Validation × CQRS showcase
- `CQRS-103` Validation docs cross-link
- [Repository sample](https://github.com/TarekNajem04/Jeninnet.CQRS/tree/main/samples/Jeninnet.CQRS.Sample.ValidationShowcase)
