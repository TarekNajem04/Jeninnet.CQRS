//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//
namespace Jeninnet.CQRS.Sagas.Tests;

/// <summary>
/// Timeline characterization: ordered transitions, timeout marking, reverse compensation, fault
/// entries, bounded retention, and catalog resolution.
/// </summary>
[TestClass]
public sealed class SagaTimelineTests {
    public TestContext? TestContext { get; set; }

    [TestMethod]
    public async Task OrderTimeline_RecordsTransitionsInOrderAsync() {
        // Arrange
        var services = CreateServices();
        services.AddTransient<ICommandHandler<ReserveStock>, NoOpReserveStockHandler>();
        services.AddTransient<ICommandHandler<ShipOrder>, NoOpShipOrderHandler>();
        services.AddCqrsSagas<OrderSaga>();
        services.AddCqrsSagaTimeline();
        await using var provider = services.BuildServiceProvider();
        var broker = provider.GetRequiredService<ICqrsBroker>();

        // Act
        await broker.PublishAsync(new OrderPlaced("timeline-1"), TestContext!.CancellationToken).ConfigureAwait(false);
        await broker.PublishAsync(new PaymentTaken("timeline-1", "payment-1"), TestContext.CancellationToken).ConfigureAwait(false);

        var stateType = typeof(OrderSagaState).AssemblyQualifiedName!;
        var entries = await provider.GetRequiredService<ISagaTimelineStore>()
            .ListAsync(stateType, "timeline-1", 10, TestContext.CancellationToken).ConfigureAwait(false);

        // Assert
        MSTestAssertions.That(() => entries.Should().HaveCount(2));
        MSTestAssertions.That(() => entries[0].Kind.Should().Be(SagaTimelineKind.Transition));
        MSTestAssertions.That(() => entries[0].FromState.Should().BeNull());
        MSTestAssertions.That(() => entries[0].ToState.Should().Be("AwaitingPayment"));
        MSTestAssertions.That(() => entries[0].MessageType.Should().Be("OrderPlaced"));
        MSTestAssertions.That(() => entries[0].Status.Should().Be("Created"));
        MSTestAssertions.That(() => entries[0].Version.GetValueOrDefault().Should().Be(1));
        MSTestAssertions.That(() => entries[0].IsTimeout.Should().BeFalse());
        MSTestAssertions.That(() => entries[1].FromState.Should().Be("AwaitingPayment"));
        MSTestAssertions.That(() => entries[1].ToState.Should().Be("Completed"));
        MSTestAssertions.That(() => entries[1].MessageType.Should().Be("PaymentTaken"));
        MSTestAssertions.That(() => entries[1].Status.Should().Be("Transitioned"));
        MSTestAssertions.That(() => entries[1].Version.GetValueOrDefault().Should().Be(2));

        var catalog = provider.GetRequiredService<ISagaAdminCatalog>();
        MSTestAssertions.That(() => catalog.ResolveStateType("OrderSagaState").Should().Be(stateType));
        MSTestAssertions.That(() => catalog.IsTerminal("OrderSagaState", "Completed").Should().BeTrue());
        MSTestAssertions.That(() => catalog.IsTerminal("OrderSagaState", "AwaitingPayment").Should().BeFalse());
    }

    [TestMethod]
    public async Task TimeoutTimeline_MarksScheduledTransitionAsync() {
        // Arrange
        var services = CreateServices();
        services.AddCqrsDeferredDelivery();
        services.AddCqrsSagas<TimeoutSaga>();
        services.AddCqrsSagaTimeline();
        await using var provider = services.BuildServiceProvider();
        var broker = provider.GetRequiredService<ICqrsBroker>();

        // Act: publish the scheduled event directly so the test does not wait on wall-clock time.
        await broker.PublishAsync(new TimeoutStarted("timeline-timeout"), TestContext!.CancellationToken).ConfigureAwait(false);
        await broker.PublishAsync(new TimeoutElapsed("timeline-timeout"), TestContext.CancellationToken).ConfigureAwait(false);

        var stateType = typeof(TimeoutSagaState).AssemblyQualifiedName!;
        var entries = await provider.GetRequiredService<ISagaTimelineStore>()
            .ListAsync(stateType, "timeline-timeout", 10, TestContext!.CancellationToken).ConfigureAwait(false);

        // Assert
        MSTestAssertions.That(() => entries.Should().HaveCount(2));
        MSTestAssertions.That(() => entries[1].IsTimeout.Should().BeTrue());
        MSTestAssertions.That(() => entries[1].MessageType.Should().Be("TimeoutElapsed"));
        MSTestAssertions.That(() => entries[1].ToState.Should().Be("TimedOut"));
    }

    [TestMethod]
    public async Task CompensationTimeline_RecordsUndoStepsBeforeFailureTransitionAsync() {
        // Arrange
        var services = CreateServices();
        services.AddTransient<ICommandHandler<TimelineCompensationCommand>, NoOpCompensationHandler>();
        services.AddCqrsSagas<TimelineCompensationSaga>();
        services.AddCqrsSagaTimeline();
        await using var provider = services.BuildServiceProvider();
        var broker = provider.GetRequiredService<ICqrsBroker>();

        // Act
        await broker.PublishAsync(new TimelineCompensationStarted("timeline-comp"), TestContext!.CancellationToken).ConfigureAwait(false);
        await broker.PublishAsync(new TimelineCompensationFailed("timeline-comp"), TestContext.CancellationToken).ConfigureAwait(false);

        var stateType = typeof(TimelineCompensationState).AssemblyQualifiedName!;
        var entries = await provider.GetRequiredService<ISagaTimelineStore>()
            .ListAsync(stateType, "timeline-comp", 10, TestContext!.CancellationToken).ConfigureAwait(false);

        // Assert
        MSTestAssertions.That(() => entries.Should().HaveCount(4));
        MSTestAssertions.That(() => entries[0].Kind.Should().Be(SagaTimelineKind.Transition));
        MSTestAssertions.That(() => entries[1].Kind.Should().Be(SagaTimelineKind.Compensation));
        MSTestAssertions.That(() => entries[1].StepId.Should().Be("step-2"));
        MSTestAssertions.That(() => entries[2].Kind.Should().Be(SagaTimelineKind.Compensation));
        MSTestAssertions.That(() => entries[2].StepId.Should().Be("step-1"));
        MSTestAssertions.That(() => entries[3].Kind.Should().Be(SagaTimelineKind.Transition));
        MSTestAssertions.That(() => entries[3].ToState.Should().Be("Faulted"));
    }

    [TestMethod]
    public async Task FaultTimeline_RecordsTheSavedTransitionAndTheFailureAsync() {
        // Arrange
        var services = CreateServices();
        services.AddTransient<ICommandHandler<ReserveStock>, ThrowingReserveStockHandler>();
        services.AddCqrsSagas<OrderSaga>();
        services.AddCqrsSagaTimeline();
        await using var provider = services.BuildServiceProvider();
        var broker = provider.GetRequiredService<ICqrsBroker>();

        // Act
        var thrown = await CaptureAsync(() =>
            broker.PublishAsync(new OrderPlaced("timeline-fault"), TestContext!.CancellationToken)).ConfigureAwait(false);

        var stateType = typeof(OrderSagaState).AssemblyQualifiedName!;
        var entries = await provider.GetRequiredService<ISagaTimelineStore>()
            .ListAsync(stateType, "timeline-fault", 10, TestContext!.CancellationToken).ConfigureAwait(false);

        // Assert: the follow-up failure is durable and retried, so the publisher is not failed.
        MSTestAssertions.That(() => thrown.Should().BeNull());
        MSTestAssertions.That(() => entries.Should().HaveCount(2));
        var transition = entries.Single(entry => entry.Kind == SagaTimelineKind.Transition);
        var fault = entries.Single(entry => entry.Kind == SagaTimelineKind.Fault);
        MSTestAssertions.That(() => transition.ToState.Should().Be("AwaitingPayment"));
        MSTestAssertions.That(() => fault.ErrorType.Should().Be(nameof(InvalidOperationException)));
        MSTestAssertions.That(() => fault.ErrorMessage.Should().Contain("reserve failed"));
    }

    [TestMethod]
    public async Task TimelineStore_TrimsOldEntriesAsync() {
        // Arrange
        var store = new InMemorySagaTimelineStore(Options.Create(new SagaTimelineOptions { MaxEntriesPerSaga = 2 }));

        // Act
        for(var index = 0; index < 3; index++) {
            await store.AppendAsync(new SagaTimelineEntry(
                "trim-1",
                "trim.type",
                new DateTimeOffset(2026, 12, 5, 10, index, 0, TimeSpan.Zero),
                SagaTimelineKind.Transition,
                ToState: index.ToString())).ConfigureAwait(false);
        }

        var entries = await store.ListAsync("trim.type", "trim-1", 10, TestContext!.CancellationToken).ConfigureAwait(false);

        // Assert
        MSTestAssertions.That(() => entries.Should().HaveCount(2));
        MSTestAssertions.That(() => entries[0].ToState.Should().Be("1"));
        MSTestAssertions.That(() => entries[1].ToState.Should().Be("2"));
    }

    private static ServiceCollection CreateServices() {
        var services = new ServiceCollection();
        services.AddTransient<ICommandDispatcher, CommandDispatcher>();
        services.AddTransient<IQueryDispatcher, QueryDispatcher>();
        services.AddTransient<ICqrsBroker, CqrsBroker>();

        return services;
    }

    private static async Task<Exception?> CaptureAsync(Func<Task> action) {
        try {
            await action().ConfigureAwait(false);

            return null;
        }
        catch(Exception exception) {
            return exception;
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

    private sealed class NoOpCompensationHandler : ICommandHandler<TimelineCompensationCommand> {
        public Task<Unit> HandleAsync(TimelineCompensationCommand command, CancellationToken cancellationToken) =>
            Task.FromResult(Unit.Value);
    }

    private sealed class ThrowingReserveStockHandler : ICommandHandler<ReserveStock> {
        public Task<Unit> HandleAsync(ReserveStock command, CancellationToken cancellationToken) =>
            throw new InvalidOperationException("reserve failed");
    }
}
