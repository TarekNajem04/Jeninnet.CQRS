//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//
namespace Jeninnet.CQRS.Tests;

/// <summary>Runs the shared outbox-store conformance suite against the in-memory store.</summary>
[TestClass]
public sealed class InMemoryOutboxStoreConformanceTests : OutboxStoreConformanceTests {
    private InMemoryOutboxStore _store = null!;

    [TestInitialize]
    public void CreateStoreForTest() => _store = new InMemoryOutboxStore();

    /// <inheritdoc />
    protected override IOutboxStore CreateStore() => _store;

    /// <inheritdoc />
    protected override IOutboxStore CreatePeerStore() => _store;
}
