//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//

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

            // The documented CLI form uses the simple state name; the store resolves it through
            // ISagaAdminCatalog before querying the assembly-qualified row key.
            var bySimpleName = await admin.GetAsync(nameof(OrderSagaState), "order-admin", TestContext.CancellationToken).ConfigureAwait(false);
            MSTestAssertions.That(() => bySimpleName.Should().NotBeNull());

            var marked = await admin.MarkTerminalAsync("tester", stateType, "order-admin", TestContext.CancellationToken).ConfigureAwait(false);
            MSTestAssertions.That(() => marked.Success.Should().BeTrue());

            var terminal = await admin.GetAsync(stateType, "order-admin", TestContext.CancellationToken).ConfigureAwait(false);
            MSTestAssertions.That(() => terminal!.Summary.Status.Should().Be("Faulted"));

            var audit = (InMemoryAdminAuditSink)provider.GetRequiredService<IAdminAuditSink>();
            MSTestAssertions.That(() => audit.Records.Should().Contain(record => record.Operation == "action:terminate" && record.Success));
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

    [TestMethod]
    public async Task Saga_Actions_List_Retry_And_Reject_DuplicateAsync() {
        var file = NewDbFile();
        try {
            await using var provider = BuildHost(file);
            var cancellationToken = TestContext!.CancellationToken;
            var calls = provider.GetRequiredService<List<string>>();
            await provider.GetRequiredService<ICqrsBroker>()
                .PublishAsync(new OrderPlaced("order-action"), cancellationToken).ConfigureAwait(false);
            var before = calls.Count;

            var stateType = typeof(OrderSagaState).AssemblyQualifiedName!;
            var catalog = provider.GetRequiredService<ISagaAdminCatalog>();
            var actions = catalog.GetActions(stateType);
            var actionNames = actions.Select(static action => action.Name).ToList();
            MSTestAssertions.That(() => actionNames.Should().Contain("retry"));
            MSTestAssertions.That(() => actionNames.Should().Contain("terminate"));

            var admin = provider.GetRequiredService<ISagaAdminStore>();
            var unknown = await admin.ExecuteActionAsync("tester", stateType, "order-action", "missing", cancellationToken).ConfigureAwait(false);
            var first = await admin.ExecuteActionAsync("tester", stateType, "order-action", "retry", cancellationToken).ConfigureAwait(false);
            var duplicate = await admin.ExecuteActionAsync("tester", stateType, "order-action", "retry", cancellationToken).ConfigureAwait(false);

            MSTestAssertions.That(() => unknown.Executed.Should().BeFalse());
            MSTestAssertions.That(() => unknown.Error.Should().Contain("not declared"));
            MSTestAssertions.That(() => first.Executed.Should().BeTrue());
            MSTestAssertions.That(() => calls.Count.Should().Be(before + 1));
            MSTestAssertions.That(() => duplicate.Duplicate.Should().BeTrue());
            MSTestAssertions.That(() => duplicate.Executed.Should().BeFalse());
            MSTestAssertions.That(() => calls.Count.Should().Be(before + 1));

            var audit = (InMemoryAdminAuditSink)provider.GetRequiredService<IAdminAuditSink>();
            var successAudit = audit.Records.Single(record => record.Operation == "action:retry" && record.Success);
            var rejectedAudit = audit.Records.Single(record => record.Operation == "action:retry" && !record.Success);

            MSTestAssertions.That(() => successAudit.Actor.Should().Be("tester"));
            MSTestAssertions.That(() => successAudit.Target.Should().Contain("OrderSagaState"));
            MSTestAssertions.That(() => successAudit.Target.Should().Contain("/order-action"));
            MSTestAssertions.That(() => successAudit.Affected.Should().Be(1));
            MSTestAssertions.That(() => rejectedAudit.Error.Should().Contain("already claimed"));
        }
        finally {
            TryDelete(file);
        }
    }

    [TestMethod]
    public async Task Saga_Actions_Terminate_And_Reject_TerminalActionsAsync() {
        var file = NewDbFile();
        try {
            await using var provider = BuildHost(file);
            var cancellationToken = TestContext!.CancellationToken;
            await provider.GetRequiredService<ICqrsBroker>()
                .PublishAsync(new OrderPlaced("order-terminal"), cancellationToken).ConfigureAwait(false);

            var stateType = typeof(OrderSagaState).AssemblyQualifiedName!;
            var admin = provider.GetRequiredService<ISagaAdminStore>();
            var terminated = await admin.ExecuteActionAsync("tester", stateType, "order-terminal", "terminate", cancellationToken).ConfigureAwait(false);
            var rejected = await admin.ExecuteActionAsync("tester", stateType, "order-terminal", "retry", cancellationToken).ConfigureAwait(false);
            var details = await admin.GetAsync(stateType, "order-terminal", cancellationToken).ConfigureAwait(false);

            MSTestAssertions.That(() => terminated.Executed.Should().BeTrue());
            MSTestAssertions.That(() => details!.Summary.Status.Should().Be("Faulted"));
            MSTestAssertions.That(() => rejected.Found.Should().BeTrue());
            MSTestAssertions.That(() => rejected.Executed.Should().BeFalse());
            MSTestAssertions.That(() => rejected.Error.Should().Contain("terminal"));
        }
        finally {
            TryDelete(file);
        }
    }

    [TestMethod]
    public async Task Saga_Compensate_Action_RunsDeclaredStepsOnceAsync() {
        var file = NewDbFile();
        try {
            await using var provider = BuildCompensatingHost(file);
            var cancellationToken = TestContext!.CancellationToken;
            var calls = provider.GetRequiredService<List<string>>();
            await provider.GetRequiredService<ICqrsBroker>()
                .PublishAsync(new CompensationStarted("comp-1"), cancellationToken).ConfigureAwait(false);

            var stateType = typeof(CompensationSagaState).AssemblyQualifiedName!;
            var admin = provider.GetRequiredService<ISagaAdminStore>();
            var first = await admin.ExecuteActionAsync("tester", stateType, "comp-1", "compensate", cancellationToken).ConfigureAwait(false);
            var duplicate = await admin.ExecuteActionAsync("tester", stateType, "comp-1", "compensate", cancellationToken).ConfigureAwait(false);
            var details = await admin.GetAsync(stateType, "comp-1", cancellationToken).ConfigureAwait(false);

            MSTestAssertions.That(() => first.Executed.Should().BeTrue());
            MSTestAssertions.That(() => calls.Should().Equal(["two", "one"]));
            MSTestAssertions.That(() => duplicate.Duplicate.Should().BeFalse());
            MSTestAssertions.That(() => duplicate.Executed.Should().BeFalse());
            MSTestAssertions.That(() => duplicate.Error.Should().Contain("terminal"));
            MSTestAssertions.That(() => details!.Summary.Status.Should().Be("Faulted"));
        }
        finally {
            TryDelete(file);
        }
    }

    [TestMethod]
    public async Task Saga_Actions_ConcurrentRetry_OnlyOneClaimsAsync() {
        var file = NewDbFile();
        try {
            await using var provider = BuildHost(file);
            var cancellationToken = TestContext!.CancellationToken;
            var calls = provider.GetRequiredService<List<string>>();
            await provider.GetRequiredService<ICqrsBroker>()
                .PublishAsync(new OrderPlaced("order-race"), cancellationToken).ConfigureAwait(false);
            var before = calls.Count;

            var stateType = typeof(OrderSagaState).AssemblyQualifiedName!;
            var admin = provider.GetRequiredService<ISagaAdminStore>();
            var results = await Task.WhenAll(
                admin.ExecuteActionAsync("tester", stateType, "order-race", "retry", cancellationToken),
                admin.ExecuteActionAsync("tester", stateType, "order-race", "retry", cancellationToken)).ConfigureAwait(false);

            MSTestAssertions.That(() => results.Count(static result => result.Executed).Should().Be(1));
            MSTestAssertions.That(() => results.Count(static result => result.Duplicate).Should().Be(1));
            MSTestAssertions.That(() => calls.Count.Should().Be(before + 1));
        }
        finally {
            TryDelete(file);
        }
    }

    private static string NewDbFile() =>
        Path.Combine(Path.GetTempPath(), $"cqrs132-saga-{Guid.NewGuid():N}.db");

    private static ServiceProvider BuildHost(string file) {
        var services = new ServiceCollection();
        services.AddTransient<ICommandDispatcher, CommandDispatcher>();
        services.AddTransient<IQueryDispatcher, QueryDispatcher>();
        services.AddTransient<ICqrsBroker, CqrsBroker>();
        services.AddSingleton(new List<string>());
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

    private static ServiceProvider BuildCompensatingHost(string file) {
        var services = new ServiceCollection();
        services.AddTransient<ICommandDispatcher, CommandDispatcher>();
        services.AddTransient<IQueryDispatcher, QueryDispatcher>();
        services.AddTransient<ICqrsBroker, CqrsBroker>();
        services.AddSingleton(new List<string>());
        services.AddTransient<ICommandHandler<CompensationCommand>, CompensationHandler>();
        services.AddCqrsEfSagas<CompensatingSaga>(db => db.UseSqlite($"Data Source={file}"));
        services.AddCqrsEfSagaAdministration();
        var provider = services.BuildServiceProvider();

        using var scope = provider.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<IDbContextFactory<SagaDbContext>>().CreateDbContext();
        db.Database.EnsureCreated();

        return provider;
    }

    private sealed class ReserveStockHandler(List<string> calls) : ICommandHandler<ReserveStock> {
        public Task<Unit> HandleAsync(ReserveStock command, CancellationToken cancellationToken) {
            calls.Add($"reserve:{command.OrderId}");

            return Task.FromResult(Unit.Value);
        }
    }

    private sealed class CompensationHandler(List<string> calls) : ICommandHandler<CompensationCommand> {
        public Task<Unit> HandleAsync(CompensationCommand command, CancellationToken cancellationToken) {
            calls.Add(command.Name);

            return Task.FromResult(Unit.Value);
        }
    }

    private static void TryDelete(string file) {
        try {
            File.Delete(file);
        }
        catch(IOException) {
            // The SQLite connection pool may still hold the file; the temp file is harmless.
        }
    }

    private sealed class ShipOrderHandler : ICommandHandler<ShipOrder> {
        public Task<Unit> HandleAsync(ShipOrder command, CancellationToken cancellationToken) => Task.FromResult(Unit.Value);
    }
}
