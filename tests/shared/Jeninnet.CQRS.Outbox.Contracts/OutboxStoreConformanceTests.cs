//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//
namespace Jeninnet.CQRS.Outbox.Contracts;

/// <summary>A notification used by the outbox store conformance suite.</summary>
public sealed record ConformanceNotification(string Name) : INotification;

/// <summary>A void command used by the outbox store conformance suite.</summary>
public sealed record ConformanceCommand(string Name) : ICommand;

/// <summary>
/// Reusable behavioral contract for <see cref="IOutboxStore"/> implementations. Derive a test
/// class, provide the store and a peer over the same backing storage, and the suite verifies the
/// staging, lease, ownership, retry, and versioning semantics every implementation must share.
/// </summary>
public abstract class OutboxStoreConformanceTests {
    private static readonly DateTimeOffset _now = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);

    /// <summary>Creates the store under test.</summary>
    protected abstract IOutboxStore CreateStore();

    /// <summary>
    /// Creates a second store over the same backing storage. For an in-memory store this may be
    /// the same instance; durable stores must open a second context/connection.
    /// </summary>
    protected abstract IOutboxStore CreatePeerStore();

    [TestMethod]
    public async Task Stage_List_And_Complete_RoundTripAsync() {
        var store = CreateStore();
        var first = await store.StageAsync(Notification("first"), TestContext.CancellationToken).ConfigureAwait(false);
        var second = await store.StageAsync(Notification("second"), TestContext.CancellationToken).ConfigureAwait(false);

        var listed = await store.ListAsync(TestContext.CancellationToken).ConfigureAwait(false);
        listed.Should().HaveCount(2);
        listed.Select(static item => ((ConformanceNotification)item.Notification.Command).Name).Should().Equal("first", "second");

        await store.CompleteAsync(first, TestContext.CancellationToken).ConfigureAwait(false);
        var remaining = await store.ListAsync(TestContext.CancellationToken).ConfigureAwait(false);
        remaining.Should().HaveCount(1);
        remaining[0].Key.Should().Be(second);
    }

    [TestMethod]
    public async Task Lease_IsExclusive_And_CompleteRequiresTheOwnerAsync() {
        var store = CreateStore();
        var key = await store.StageAsync(Notification("exclusive"), TestContext.CancellationToken).ConfigureAwait(false);
        var peer = CreatePeerStore();

        var ownLease = await store.LeaseAsync("owner-a", 1, TimeSpan.FromMinutes(1), _now, TestContext.CancellationToken).ConfigureAwait(false);
        var peerLease = await peer.LeaseAsync("owner-b", 1, TimeSpan.FromMinutes(1), _now, TestContext.CancellationToken).ConfigureAwait(false);

        ownLease.Should().HaveCount(1);
        peerLease.Should().BeEmpty();
        (await store.CompleteLeaseAsync(key, "owner-b", _now, TestContext.CancellationToken).ConfigureAwait(false)).Should().BeFalse();
        (await store.CompleteLeaseAsync(key, "owner-a", _now, TestContext.CancellationToken).ConfigureAwait(false)).Should().BeTrue();
        (await store.ListAsync(TestContext.CancellationToken).ConfigureAwait(false)).Should().BeEmpty();
    }

    [TestMethod]
    public async Task LeaseExpiry_AllowsAnotherOwnerToReclaimAsync() {
        var store = CreateStore();
        await store.StageAsync(Notification("expiry"), TestContext.CancellationToken).ConfigureAwait(false);

        var first = await store.LeaseAsync("owner-a", 1, TimeSpan.FromSeconds(10), _now, TestContext.CancellationToken).ConfigureAwait(false);
        first.Should().HaveCount(1);

        var during = await CreatePeerStore().LeaseAsync("owner-b", 1, TimeSpan.FromSeconds(10), _now.AddSeconds(5), TestContext.CancellationToken).ConfigureAwait(false);
        during.Should().BeEmpty();

        var after = await CreatePeerStore().LeaseAsync("owner-b", 1, TimeSpan.FromSeconds(10), _now.AddSeconds(11), TestContext.CancellationToken).ConfigureAwait(false);
        after.Should().HaveCount(1);
    }

    [TestMethod]
    public async Task FailLease_RecordsAttempts_AndBackoffAsync() {
        var store = CreateStore();
        var key = await store.StageAsync(Command("retry", version: 3), TestContext.CancellationToken).ConfigureAwait(false);
        await store.LeaseAsync("owner-a", 1, TimeSpan.FromMinutes(1), _now, TestContext.CancellationToken).ConfigureAwait(false);

        (await store.FailLeaseAsync(key, "owner-a", new InvalidOperationException("boom"), 1, _now.AddSeconds(5), _now, TestContext.CancellationToken).ConfigureAwait(false)).Should().BeTrue();
        (await store.LeaseAsync("owner-a", 1, TimeSpan.FromMinutes(1), _now, TestContext.CancellationToken).ConfigureAwait(false)).Should().BeEmpty();

        var retry = await store.LeaseAsync("owner-a", 1, TimeSpan.FromMinutes(1), _now.AddSeconds(5), TestContext.CancellationToken).ConfigureAwait(false);
        retry.Should().HaveCount(1);
        retry[0].Attempts.Should().Be(1);
        retry[0].Envelope.Version.Should().Be(3);
    }

    [TestMethod]
    public async Task ReleaseLease_AllowsImmediateReclaimAsync() {
        var store = CreateStore();
        var key = await store.StageAsync(Notification("release"), TestContext.CancellationToken).ConfigureAwait(false);
        await store.LeaseAsync("owner-a", 1, TimeSpan.FromMinutes(1), _now, TestContext.CancellationToken).ConfigureAwait(false);

        (await store.ReleaseLeaseAsync(key, "owner-a", _now, TestContext.CancellationToken).ConfigureAwait(false)).Should().BeTrue();
        (await CreatePeerStore().LeaseAsync("owner-b", 1, TimeSpan.FromMinutes(1), _now, TestContext.CancellationToken).ConfigureAwait(false)).Should().HaveCount(1);
    }

    [TestMethod]
    public async Task CompleteAsync_RemovesAnUnleasedRowAsync() {
        var store = CreateStore();
        var key = await store.StageAsync(Notification("unleased"), TestContext.CancellationToken).ConfigureAwait(false);

        await store.CompleteAsync(key, TestContext.CancellationToken).ConfigureAwait(false);

        (await store.ListAsync(TestContext.CancellationToken).ConfigureAwait(false)).Should().BeEmpty();
    }

    [TestMethod]
    public async Task ConcurrentPeerLeases_ClaimOneRowOnlyAsync() {
        var store = CreateStore();
        await store.StageAsync(Notification("concurrent"), TestContext.CancellationToken).ConfigureAwait(false);

        var peer = CreatePeerStore();
        var first = store.LeaseAsync("owner-a", 1, TimeSpan.FromMinutes(1), _now, TestContext.CancellationToken);
        var second = peer.LeaseAsync("owner-b", 1, TimeSpan.FromMinutes(1), _now, TestContext.CancellationToken);

        var leases = await Task.WhenAll(first, second).ConfigureAwait(false);

        leases.Sum(static batch => batch.Count).Should().Be(1);
    }

    /// <summary>The MSTest context; derived classes inherit it.</summary>
    public TestContext TestContext { get; set; } = null!;

    private static OutboxNotification<ConformanceNotification> Notification(string name) =>
        new(new ConformanceNotification(name), _now);

    private static OutboxCommand<ConformanceCommand> Command(string name, int version) =>
        new(new ConformanceCommand(name), _now, version: version);
}
