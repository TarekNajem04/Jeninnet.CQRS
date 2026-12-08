//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//
namespace Jeninnet.CQRS.Sagas.EntityFrameworkCore.Tests;

/// <summary>
/// CQRS-153 EF crash-window tests: the saga row and its effect row commit in one transaction, a
/// process restart replays the effect without the original event, and a redelivered event does not
/// produce a second effect.
/// </summary>
[TestClass]
public sealed class EfSagaEffectDurabilityTests {
    public TestContext? TestContext { get; set; }

    [TestMethod]
    public async Task CrashAfterSave_ReplaysTheEffectAfterRestartAsync() {
        var file = NewDbFile();
        var log = new List<string>();
        var cancellationToken = TestContext!.CancellationToken;

        try {
            await using(var first = BuildHost(file, log)) {
                var saga = first.GetRequiredService<SagaDispatcher>();
                await first.GetRequiredService<ICqrsBroker>()
                    .PublishAsync(new OrderPlaced("ef-durable"), cancellationToken).ConfigureAwait(false);

                // The event is redelivered before the pump: state is durable, effect count stays one.
                var redelivered = await saga.DispatchAsync(new OrderPlaced("ef-durable"), typeof(OrderPlaced), cancellationToken).ConfigureAwait(false);
                MSTestAssertions.That(() => redelivered!.Status.Should().Be(SagaDispatchStatus.Ignored));

                using var scope = first.CreateScope();
                var db = scope.ServiceProvider.GetRequiredService<IDbContextFactory<SagaDbContext>>().CreateDbContext();
                MSTestAssertions.That(() => db.SagaEffects.Count().Should().Be(1));
            }

            MSTestAssertions.That(() => log.Should().BeEmpty());

            // Act: a fresh host and the effect pump recover the committed effect.
            await using var second = BuildHost(file, log);
            var completed = await second.GetRequiredService<SagaEffectDispatcher>()
                .DispatchPendingAsync(cancellationToken).ConfigureAwait(false);

            using(var verify = second.CreateScope()) {
                var db = verify.ServiceProvider.GetRequiredService<IDbContextFactory<SagaDbContext>>().CreateDbContext();
                MSTestAssertions.That(() => db.SagaEffects.Count().Should().Be(0));
            }

            MSTestAssertions.That(() => completed.Should().Be(1));
            MSTestAssertions.That(() => log.Should().Equal(["reserve:ef-durable"]));
        }
        finally {
            try {
                File.Delete(file);
            }
            catch(IOException) {
                // The SQLite connection pool may still hold the file; the temp file is harmless.
            }
        }
    }

    private static string NewDbFile() => Path.Combine(Path.GetTempPath(), $"cqrs153-saga-{Guid.NewGuid():N}.db");

    private static ServiceProvider BuildHost(string file, List<string> log) {
        var services = new ServiceCollection();
        services.AddSingleton(log);
        services.AddTransient<ICommandDispatcher, CommandDispatcher>();
        services.AddTransient<IQueryDispatcher, QueryDispatcher>();
        services.AddTransient<ICqrsBroker, CqrsBroker>();
        services.AddTransient<ICommandHandler<ReserveStock>, ReserveStockHandler>();
        services.AddTransient<ICommandHandler<ShipOrder>, ShipOrderHandler>();
        services.AddCqrsEfSagas<OrderSaga>(
            db => db.UseSqlite($"Data Source={file}"),
            static options => options.DispatchEffectsImmediately = false);

        var provider = services.BuildServiceProvider();

        using(var scope = provider.CreateScope()) {
            var db = scope.ServiceProvider.GetRequiredService<IDbContextFactory<SagaDbContext>>().CreateDbContext();
            db.Database.EnsureCreated();
        }

        return provider;
    }

    private sealed class ReserveStockHandler(List<string> log) : ICommandHandler<ReserveStock> {
        public Task<Unit> HandleAsync(ReserveStock command, CancellationToken cancellationToken) {
            log.Add($"reserve:{command.OrderId}");

            return Task.FromResult(Unit.Value);
        }
    }

    private sealed class ShipOrderHandler(List<string> log) : ICommandHandler<ShipOrder> {
        public Task<Unit> HandleAsync(ShipOrder command, CancellationToken cancellationToken) {
            log.Add($"ship:{command.OrderId}");

            return Task.FromResult(Unit.Value);
        }
    }
}
