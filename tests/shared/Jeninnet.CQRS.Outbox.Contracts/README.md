# Jeninnet.CQRS.Outbox.Contracts

Shared behavioral contract for `IOutboxStore` implementations. This is a source-only test support
project, not a standalone test project.

`OutboxStoreConformanceTests` defines the semantics every store must share: stage/list/complete,
lease exclusivity and expiry, owner-only completion and release, retry backoff, attempt/version
round-trip, unleased completion, and concurrent peer claims.

A store test project derives the suite and supplies a store plus a peer over the same backing
storage:

```csharp
[TestClass]
public sealed class MyStoreConformanceTests : OutboxStoreConformanceTests {
    protected override IOutboxStore CreateStore() => ...;
    protected override IOutboxStore CreatePeerStore() => ...;
}
```

The in-memory and EF Core stores consume this contract in their own test projects.
