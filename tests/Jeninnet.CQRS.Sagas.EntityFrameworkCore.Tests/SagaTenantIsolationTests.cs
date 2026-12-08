//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//
namespace Jeninnet.CQRS.Sagas.EntityFrameworkCore.Tests;

/// <summary>
/// CQRS-154 tenant identity: two tenants may reuse the same correlation id without sharing saga
/// state, effects, timeline rows, or admin visibility.
/// </summary>
[TestClass]
public sealed class SagaTenantIsolationTests {
    public TestContext? TestContext { get; set; }

    [TestMethod]
    public async Task TwoTenants_WithTheSameSagaId_KeepIndependentStateAndAdminViewsAsync() {
        var file = NewDbFile();
        var tenant = new AsyncLocalTenantContext();
        var calls = new List<string>();
        var cancellationToken = TestContext!.CancellationToken;

        try {
            await using var provider = BuildHost(file, tenant, calls);
            var broker = provider.GetRequiredService<ICqrsBroker>();
            var store = provider.GetRequiredService<ISagaStore>();
            var admin = provider.GetRequiredService<ISagaAdminStore>();

            using(tenant.BeginScope("tenant-a")) {
                await broker.PublishAsync(new OrderPlaced("shared"), cancellationToken).ConfigureAwait(false);
                await broker.PublishAsync(new PaymentTaken("shared", "pay-a"), cancellationToken).ConfigureAwait(false);
            }

            using(tenant.BeginScope("tenant-b")) {
                await broker.PublishAsync(new OrderPlaced("shared"), cancellationToken).ConfigureAwait(false);
                await broker.PublishAsync(new PaymentTaken("shared", "pay-b"), cancellationToken).ConfigureAwait(false);
            }

            // The pump runs without an ambient tenant and must lease every tenant's effects,
            // entering the stored tenant scope for each one.
            var completed = await provider.GetRequiredService<SagaEffectDispatcher>()
                .DispatchPendingAsync(cancellationToken).ConfigureAwait(false);
            MSTestAssertions.That(() => completed.Should().Be(4));
            MSTestAssertions.That(() => calls.Should().Contain("tenant-a:ReserveStock").And.Contain("tenant-b:ReserveStock"));
            MSTestAssertions.That(() => calls.Should().Contain("tenant-a:ShipOrder").And.Contain("tenant-b:ShipOrder"));

            using(tenant.BeginScope("tenant-a")) {
                var stateA = await store.LoadAsync("shared", typeof(OrderSagaState), cancellationToken).ConfigureAwait(false);
                var listedA = await admin.ListAsync(new AdminMessageFilter(), cancellationToken).ConfigureAwait(false);
                var detailsA = await admin.GetAsync(nameof(OrderSagaState), "shared", cancellationToken).ConfigureAwait(false);

                MSTestAssertions.That(() => ((OrderSagaState)stateA!.State).PaymentId.Should().Be("pay-a"));
                MSTestAssertions.That(() => listedA.Should().HaveCount(1));
                MSTestAssertions.That(() => listedA[0].TenantId.Should().Be("tenant-a"));
                MSTestAssertions.That(() => detailsA!.Payload.Should().Contain("pay-a"));
            }

            using(tenant.BeginScope("tenant-b")) {
                var stateB = await store.LoadAsync("shared", typeof(OrderSagaState), cancellationToken).ConfigureAwait(false);
                var listedB = await admin.ListAsync(new AdminMessageFilter(), cancellationToken).ConfigureAwait(false);

                MSTestAssertions.That(() => ((OrderSagaState)stateB!.State).PaymentId.Should().Be("pay-b"));
                MSTestAssertions.That(() => listedB.Should().HaveCount(1));
                MSTestAssertions.That(() => listedB[0].TenantId.Should().Be("tenant-b"));
            }

            // An ambient tenant wins over an explicit filter; an admin request cannot cross tenants.
            using(tenant.BeginScope("tenant-a")) {
                var crossTenant = await admin.ListAsync(new AdminMessageFilter { TenantId = "tenant-b" }, cancellationToken).ConfigureAwait(false);
                MSTestAssertions.That(() => crossTenant.Should().HaveCount(1));
                MSTestAssertions.That(() => crossTenant[0].TenantId.Should().Be("tenant-a"));
            }

            // The durable timeline is tenant-scoped too.
            var timeline = provider.GetRequiredService<ISagaTimelineStore>();
            var marker = new SagaTimelineEntry(
                "shared",
                typeof(OrderSagaState).AssemblyQualifiedName!,
                DateTimeOffset.UtcNow,
                SagaTimelineKind.Transition,
                ToState: "tenant-a-only");

            using(tenant.BeginScope("tenant-a")) {
                await timeline.AppendAsync(marker, cancellationToken).ConfigureAwait(false);
            }

            using(tenant.BeginScope("tenant-b")) {
                var otherTimeline = await timeline.ListAsync(marker.StateType, marker.SagaId, 50, cancellationToken).ConfigureAwait(false);
                MSTestAssertions.That(() => otherTimeline.Should().NotContain(entry => entry.ToState == "tenant-a-only"));
            }

            using(tenant.BeginScope("tenant-a")) {
                var ownTimeline = await timeline.ListAsync(marker.StateType, marker.SagaId, 50, cancellationToken).ConfigureAwait(false);
                MSTestAssertions.That(() => ownTimeline.Should().Contain(entry => entry.ToState == "tenant-a-only"));
            }

            // Without an ambient tenant (system/CLI scope), the explicit filter is authoritative.
            var systemView = await admin.ListAsync(new AdminMessageFilter { TenantId = "tenant-b" }, cancellationToken).ConfigureAwait(false);
            MSTestAssertions.That(() => systemView.Should().HaveCount(1));
            MSTestAssertions.That(() => systemView[0].TenantId.Should().Be("tenant-b"));

            // Retention archives the terminal rows of every tenant with their tenant id intact.
            var retention = new EfSagaRetentionStore(
                provider.GetRequiredService<IDbContextFactory<SagaDbContext>>(),
                provider.GetServices<ISaga>());
            var sweep = await retention.SweepAsync(
                new RetentionPolicy { Retention = TimeSpan.Zero, Action = RetentionAction.Archive },
                DateTimeOffset.UtcNow.AddSeconds(1),
                10,
                dryRun: false,
                cancellationToken).ConfigureAwait(false);

            using var verify = provider.CreateScope();
            var db = verify.ServiceProvider.GetRequiredService<IDbContextFactory<SagaDbContext>>().CreateDbContext();
            var archivedTenants = db.SagaArchive.Select(row => row.TenantId).OrderBy(value => value).ToList();

            MSTestAssertions.That(() => sweep.Archived.Should().Be(2));
            MSTestAssertions.That(() => archivedTenants.Should().Equal(["tenant-a", "tenant-b"]));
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

    private static string NewDbFile() => Path.Combine(Path.GetTempPath(), $"cqrs154-saga-{Guid.NewGuid():N}.db");

    private static ServiceProvider BuildHost(string file, AsyncLocalTenantContext tenant, List<string> calls) {
        var services = new ServiceCollection();
        services.AddSingleton(calls);
        services.AddSingleton<ITenantContext>(tenant);
        services.AddSingleton<TenantAccessor>();
        services.AddTransient<ICommandDispatcher, CommandDispatcher>();
        services.AddTransient<IQueryDispatcher, QueryDispatcher>();
        services.AddTransient<ICqrsBroker, CqrsBroker>();
        services.AddTransient<ICommandHandler<ReserveStock>, RecordingHandler<ReserveStock>>();
        services.AddTransient<ICommandHandler<ShipOrder>, RecordingHandler<ShipOrder>>();
        services.AddCqrsEfSagas<OrderSaga>(
            db => db.UseSqlite($"Data Source={file}"),
            static options => options.DispatchEffectsImmediately = false);
        services.AddCqrsEfSagaAdministration();
        services.AddCqrsEfSagaTimeline();

        var provider = services.BuildServiceProvider();

        using(var scope = provider.CreateScope()) {
            var db = scope.ServiceProvider.GetRequiredService<IDbContextFactory<SagaDbContext>>().CreateDbContext();
            db.Database.EnsureCreated();
        }

        return provider;
    }

    private sealed class RecordingHandler<TCommand>(List<string> calls, ITenantContext tenant) : ICommandHandler<TCommand>
        where TCommand : ICommand {
        public Task<Unit> HandleAsync(TCommand command, CancellationToken cancellationToken) {
            calls.Add($"{tenant.Current}:{typeof(TCommand).Name}");

            return Task.FromResult(Unit.Value);
        }
    }
}
