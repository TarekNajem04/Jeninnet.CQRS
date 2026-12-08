//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//
namespace Jeninnet.CQRS.Sagas.Tests;

/// <summary>CQRS-154: the in-memory store and timeline keep tenants on separate keys.</summary>
[TestClass]
public sealed class SagaTenantIsolationTests {
    public TestContext? TestContext { get; set; }

    [TestMethod]
    public async Task TwoTenants_WithTheSameSagaId_DoNotShareStateOrProgressAsync() {
        var tenant = new AsyncLocalTenantContext();
        var serializer = new JsonMessageSerializer(Options.Create(new JsonMessageSerializerOptions()));
        var store = new InMemorySagaStore(serializer, TimeProvider.System, tenant);
        var cancellationToken = TestContext!.CancellationToken;

        using(tenant.BeginScope("tenant-a")) {
            await store.SaveAsync(
                "shared",
                typeof(OrderSagaState),
                new OrderSagaState { CurrentState = "AwaitingPayment", OrderId = "a" },
                0,
                SagaProgress.Empty,
                cancellationToken).ConfigureAwait(false);
        }

        using(tenant.BeginScope("tenant-b")) {
            await store.SaveAsync(
                "shared",
                typeof(OrderSagaState),
                new OrderSagaState { CurrentState = "Completed", OrderId = "b" },
                0,
                SagaProgress.Empty,
                cancellationToken).ConfigureAwait(false);
        }

        using(tenant.BeginScope("tenant-a")) {
            var first = await store.LoadAsync("shared", typeof(OrderSagaState), cancellationToken).ConfigureAwait(false);
            var count = await store.CountAsync(typeof(OrderSagaState), cancellationToken).ConfigureAwait(false);

            MSTestAssertions.That(() => ((OrderSagaState)first!.State).OrderId.Should().Be("a"));
            MSTestAssertions.That(() => first!.State.CurrentState.Should().Be("AwaitingPayment"));
            MSTestAssertions.That(() => count.Should().Be(1));
        }

        using(tenant.BeginScope("tenant-b")) {
            var second = await store.LoadAsync("shared", typeof(OrderSagaState), cancellationToken).ConfigureAwait(false);

            MSTestAssertions.That(() => ((OrderSagaState)second!.State).OrderId.Should().Be("b"));
            MSTestAssertions.That(() => second!.State.CurrentState.Should().Be("Completed"));
        }
    }

    [TestMethod]
    public async Task InMemoryTimeline_IsTenantScopedAsync() {
        var tenant = new AsyncLocalTenantContext();
        var store = new InMemorySagaTimelineStore(Options.Create(new SagaTimelineOptions()), tenant);
        var entry = new SagaTimelineEntry(
            "timeline-1",
            typeof(OrderSagaState).AssemblyQualifiedName!,
            DateTimeOffset.UtcNow,
            SagaTimelineKind.Transition,
            ToState: "AwaitingPayment");

        using(tenant.BeginScope("tenant-a")) {
            await store.AppendAsync(entry, TestContext!.CancellationToken).ConfigureAwait(false);
        }

        using(tenant.BeginScope("tenant-b")) {
            var other = await store.ListAsync(entry.StateType, entry.SagaId, 10, TestContext!.CancellationToken).ConfigureAwait(false);
            MSTestAssertions.That(() => other.Should().BeEmpty());
        }

        using(tenant.BeginScope("tenant-a")) {
            var own = await store.ListAsync(entry.StateType, entry.SagaId, 10, TestContext!.CancellationToken).ConfigureAwait(false);
            MSTestAssertions.That(() => own.Should().HaveCount(1));
        }
    }
}
