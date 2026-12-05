//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//

using Jeninnet.CQRS.Administration;
using Jeninnet.CQRS.Sagas.EntityFrameworkCore.Administration;

namespace Jeninnet.CQRS.Sagas.EntityFrameworkCore.Tests;

[TestClass]
public sealed class SagaAdminStoreTests {
    public TestContext? TestContext { get; set; }

    [TestMethod]
    public async Task Saga_Admin_Lists_Inspects_And_Marks_TerminalAsync() {
        var file = Path.Combine(Path.GetTempPath(), $"cqrs73-saga-{Guid.NewGuid():N}.db");
        try {
            await using var provider = BuildHost(file);
            await provider.GetRequiredService<ICqrsBroker>()
                .PublishAsync(new OrderPlaced("order-admin"), TestContext!.CancellationToken).ConfigureAwait(false);

            var admin = provider.GetRequiredService<ISagaAdminStore>();
            var listed = await admin.ListAsync(new AdminMessageFilter { MessageType = "OrderSagaState", Limit = 10 }, TestContext.CancellationToken).ConfigureAwait(false);
            MSTestAssertions.That(() => listed.Should().HaveCount(1));
            MSTestAssertions.That(() => listed[0].Store.Should().Be("saga"));
            MSTestAssertions.That(() => listed[0].Status.Should().Be("AwaitingPayment"));

            var stateType = typeof(OrderSagaState).AssemblyQualifiedName!;
            var details = await admin.GetAsync(stateType, "order-admin", TestContext.CancellationToken).ConfigureAwait(false);
            MSTestAssertions.That(() => details.Should().NotBeNull());
            MSTestAssertions.That(() => details!.Payload.Should().Contain("AwaitingPayment"));

            var marked = await admin.MarkTerminalAsync("tester", stateType, "order-admin", TestContext.CancellationToken).ConfigureAwait(false);
            MSTestAssertions.That(() => marked.Success.Should().BeTrue());

            var terminal = await admin.GetAsync(stateType, "order-admin", TestContext.CancellationToken).ConfigureAwait(false);
            MSTestAssertions.That(() => terminal!.Summary.Status.Should().Be("Terminal"));

            var audit = (InMemoryAdminAuditSink)provider.GetRequiredService<IAdminAuditSink>();
            MSTestAssertions.That(() => audit.Records.Should().Contain(record => record.Operation == "mark-terminal" && record.Success));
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

    private static ServiceProvider BuildHost(string file) {
        var services = new ServiceCollection();
        services.AddTransient<ICommandDispatcher, CommandDispatcher>();
        services.AddTransient<IQueryDispatcher, QueryDispatcher>();
        services.AddTransient<ICqrsBroker, CqrsBroker>();
        services.AddTransient<ICommandHandler<ReserveStock>, ReserveStockHandler>();
        services.AddTransient<ICommandHandler<ShipOrder>, ShipOrderHandler>();
        services.AddCqrsEfSagas<OrderSaga>(db => db.UseSqlite($"Data Source={file}"));
        services.AddCqrsEfSagaAdministration();
        var provider = services.BuildServiceProvider();

        using var scope = provider.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<IDbContextFactory<SagaDbContext>>().CreateDbContext();
        db.Database.EnsureCreated();

        return provider;
    }

    private sealed class ReserveStockHandler : ICommandHandler<ReserveStock> {
        public Task<Unit> HandleAsync(ReserveStock command, CancellationToken cancellationToken) => Task.FromResult(Unit.Value);
    }

    private sealed class ShipOrderHandler : ICommandHandler<ShipOrder> {
        public Task<Unit> HandleAsync(ShipOrder command, CancellationToken cancellationToken) => Task.FromResult(Unit.Value);
    }
}
