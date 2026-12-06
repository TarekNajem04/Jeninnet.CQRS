//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//

namespace Jeninnet.CQRS.Sagas.EntityFrameworkCore.Tests;

/// <summary>
/// Durable timeline characterization: transitions survive a new host and the per-saga retention
/// bound is enforced in SQL.
/// </summary>
[TestClass]
public sealed class SagaTimelineEfTests {
    public TestContext? TestContext { get; set; }

    [TestMethod]
    public async Task TimelineEntries_SurviveANewProviderAsync() {
        var file = Path.Combine(Path.GetTempPath(), $"cqrs85-timeline-{Guid.NewGuid():N}.db");
        try {
            var stateType = typeof(OrderSagaState).AssemblyQualifiedName!;
            await using(var first = BuildHost(file)) {
                var broker = first.GetRequiredService<ICqrsBroker>();
                await broker.PublishAsync(new OrderPlaced("timeline-ef"), TestContext!.CancellationToken).ConfigureAwait(false);
                await broker.PublishAsync(new PaymentTaken("timeline-ef", "payment-ef"), TestContext.CancellationToken).ConfigureAwait(false);

                var entries = await first.GetRequiredService<ISagaTimelineStore>()
                    .ListAsync(stateType, "timeline-ef", 10, TestContext!.CancellationToken).ConfigureAwait(false);
                MSTestAssertions.That(() => entries.Should().HaveCount(2));
            }

            await using var second = BuildHost(file);
            var reloaded = await second.GetRequiredService<ISagaTimelineStore>()
                .ListAsync(stateType, "timeline-ef", 10, TestContext!.CancellationToken).ConfigureAwait(false);

            MSTestAssertions.That(() => reloaded.Should().HaveCount(2));
            MSTestAssertions.That(() => reloaded[0].ToState.Should().Be("AwaitingPayment"));
            MSTestAssertions.That(() => reloaded[1].ToState.Should().Be("Completed"));
        }
        finally {
            TryDelete(file);
        }
    }

    [TestMethod]
    public async Task TimelineEntries_AreTrimmedToTheConfiguredBoundAsync() {
        var file = Path.Combine(Path.GetTempPath(), $"cqrs85-trim-{Guid.NewGuid():N}.db");
        try {
            await using var provider = BuildHost(file, options => options.MaxEntriesPerSaga = 2);
            var store = provider.GetRequiredService<ISagaTimelineStore>();
            var stateType = typeof(OrderSagaState).AssemblyQualifiedName!;
            await provider.GetRequiredService<ISagaStore>()
                .SaveAsync("trim-ef", typeof(OrderSagaState), new OrderSagaState { CurrentState = "Active" }, 0, SagaProgress.Empty, TestContext!.CancellationToken)
                .ConfigureAwait(false);

            for(var index = 0; index < 3; index++) {
                await store.AppendAsync(new SagaTimelineEntry(
                    "trim-ef",
                    stateType,
                    new DateTimeOffset(2026, 12, 5, 10, index, 0, TimeSpan.Zero),
                    SagaTimelineKind.Transition,
                    ToState: index.ToString()), TestContext.CancellationToken).ConfigureAwait(false);
            }

            var entries = await store.ListAsync(stateType, "trim-ef", 10, TestContext.CancellationToken).ConfigureAwait(false);

            MSTestAssertions.That(() => entries.Should().HaveCount(2));
            MSTestAssertions.That(() => entries[0].ToState.Should().Be("1"));
            MSTestAssertions.That(() => entries[1].ToState.Should().Be("2"));
        }
        finally {
            TryDelete(file);
        }
    }

    [TestMethod]
    public async Task TimelineEntries_AreRemovedWithTheSagaAsync() {
        var file = Path.Combine(Path.GetTempPath(), $"cqrs85-delete-{Guid.NewGuid():N}.db");
        try {
            await using var provider = BuildHost(file);
            var stateType = typeof(OrderSagaState).AssemblyQualifiedName!;
            await provider.GetRequiredService<ICqrsBroker>()
                .PublishAsync(new OrderPlaced("timeline-delete"), TestContext!.CancellationToken).ConfigureAwait(false);
            var store = provider.GetRequiredService<ISagaTimelineStore>();
            var before = await store.ListAsync(stateType, "timeline-delete", 10, TestContext.CancellationToken).ConfigureAwait(false);
            MSTestAssertions.That(() => before.Should().HaveCount(1));

            await provider.GetRequiredService<ISagaStore>()
                .DeleteAsync("timeline-delete", typeof(OrderSagaState), TestContext.CancellationToken).ConfigureAwait(false);
            var after = await store.ListAsync(stateType, "timeline-delete", 10, TestContext.CancellationToken).ConfigureAwait(false);

            MSTestAssertions.That(() => after.Should().HaveCount(0));
        }
        finally {
            TryDelete(file);
        }
    }

    private static ServiceProvider BuildHost(string file, Action<SagaTimelineOptions>? configureTimeline = null) {
        var services = new ServiceCollection();
        services.AddTransient<ICommandDispatcher, CommandDispatcher>();
        services.AddTransient<IQueryDispatcher, QueryDispatcher>();
        services.AddTransient<ICqrsBroker, CqrsBroker>();
        services.AddTransient<ICommandHandler<ReserveStock>, NoOpReserveStockHandler>();
        services.AddTransient<ICommandHandler<ShipOrder>, NoOpShipOrderHandler>();
        services.AddCqrsEfSagas<OrderSaga>(db => db.UseSqlite($"Data Source={file}"));
        services.AddCqrsEfSagaTimeline(configure: configureTimeline);

        var provider = services.BuildServiceProvider();
        using var scope = provider.CreateScope();
        scope.ServiceProvider.GetRequiredService<IDbContextFactory<SagaDbContext>>()
            .CreateDbContext()
            .Database.EnsureCreated();

        return provider;
    }

    private static void TryDelete(string file) {
        try {
            File.Delete(file);
        }
        catch(IOException) {
            // The SQLite connection pool may still hold the file; the temp file is harmless.
        }
    }

    private sealed class NoOpReserveStockHandler : ICommandHandler<ReserveStock> {
        public Task<Unit> HandleAsync(ReserveStock command, CancellationToken cancellationToken) =>
            Task.FromResult(Unit.Value);
    }

    private sealed class NoOpShipOrderHandler : ICommandHandler<ShipOrder> {
        public Task<Unit> HandleAsync(ShipOrder command, CancellationToken cancellationToken) =>
            Task.FromResult(Unit.Value);
    }
}
