//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//
namespace Jeninnet.CQRS.Sagas.Tests;

/// <summary>
/// CQRS-153 crash-window tests: the state save and its follow-up effects are one durable unit, a
/// restart replays the effect without the original event, and a redelivered event cannot duplicate
/// or drop the pending effect.
/// </summary>
[TestClass]
public sealed class SagaEffectDurabilityTests {
    public TestContext? TestContext { get; set; }

    [TestMethod]
    public async Task CrashAfterSave_ReplaysTheFollowUpWithoutTheOriginalEventAsync() {
        // Arrange: immediate dispatch is disabled to hold the exact save -> dispatch crash window.
        var clock = new TestClock();
        var log = new List<string>();
        var results = new List<int>();
        var store = CreateStore(clock);
        await using var first = Build(store, clock, log, results).BuildServiceProvider();
        const string sagaId = "durable-order";
        var cancellationToken = TestContext!.CancellationToken;

        await first.GetRequiredService<ICqrsBroker>()
            .PublishAsync(new OrderPlaced(sagaId), cancellationToken).ConfigureAwait(false);

        var saved = await store.LoadAsync(sagaId, typeof(OrderSagaState), cancellationToken).ConfigureAwait(false);
        MSTestAssertions.That(() => saved.Should().NotBeNull());
        MSTestAssertions.That(() => saved!.State.CurrentState.Should().Be("AwaitingPayment"));
        MSTestAssertions.That(() => log.Should().BeEmpty());

        // Act: the event is redelivered before the pump runs. The saved state ignores it, but the
        // already-staged effect must still be there.
        var redelivered = await first.GetRequiredService<SagaDispatcher>()
            .DispatchAsync(new OrderPlaced(sagaId), typeof(OrderPlaced), cancellationToken).ConfigureAwait(false);
        MSTestAssertions.That(() => redelivered!.Status.Should().Be(SagaDispatchStatus.Ignored));
        MSTestAssertions.That(() => log.Should().BeEmpty());

        // Act: a fresh host shares the durable store and the pump recovers the effect.
        await using var second = Build(store, clock, log, results).BuildServiceProvider();
        var completed = await second.GetRequiredService<SagaEffectDispatcher>()
            .DispatchPendingAsync(cancellationToken).ConfigureAwait(false);
        var remaining = await second.GetRequiredService<ISagaEffectStore>()
            .LeaseEffectsAsync("test", 10, TimeSpan.FromMinutes(1), clock.GetUtcNow(), cancellationToken).ConfigureAwait(false);

        // Assert: exactly one follow-up ran and the effect row is gone.
        MSTestAssertions.That(() => completed.Should().Be(1));
        MSTestAssertions.That(() => log.Should().Equal([$"reserve:{sagaId}"]));
        MSTestAssertions.That(() => remaining.Should().BeEmpty());
    }

    [TestMethod]
    public async Task FailedFollowUp_IsRetriedAndDoesNotFailThePublisherAsync() {
        // Arrange: the first reservation attempt throws, then succeeds after the backoff.
        var clock = new TestClock();
        var log = new List<string>();
        var results = new List<int>();
        var state = new FlakyCommandState { FailuresRemaining = 1 };
        var store = CreateStore(clock);
        var services = Build(store, clock, log, results);
        services.AddSingleton(state);
        await using var provider = services.BuildServiceProvider();
        const string sagaId = "retry-order";
        var cancellationToken = TestContext!.CancellationToken;

        // Act: the publisher must succeed even though the effect handler fails on the first pass.
        await provider.GetRequiredService<ICqrsBroker>()
            .PublishAsync(new OrderPlaced(sagaId), cancellationToken).ConfigureAwait(false);
        MSTestAssertions.That(() => log.Should().BeEmpty());

        var first = await provider.GetRequiredService<SagaEffectDispatcher>()
            .DispatchPendingAsync(cancellationToken).ConfigureAwait(false);
        clock.Advance(TimeSpan.FromSeconds(1));
        var completed = await provider.GetRequiredService<SagaEffectDispatcher>()
            .DispatchPendingAsync(cancellationToken).ConfigureAwait(false);

        // Assert: the retry runs once and the effect is durable, not lost.
        MSTestAssertions.That(() => first.Should().Be(0));
        MSTestAssertions.That(() => completed.Should().Be(1));
        MSTestAssertions.That(() => log.Should().Equal([$"reserve:{sagaId}"]));
    }

    [TestMethod]
    public async Task ResultCommandAndNotificationFollowUps_ExecuteThroughTheEffectExecutorAsync() {
        // Arrange: the executor closes the open generic broker methods from the stored types.
        var clock = new TestClock();
        var log = new List<string>();
        var results = new List<int>();
        var notifications = new List<string>();
        var services = new ServiceCollection();
        services.AddSingleton(log);
        services.AddSingleton(results);
        services.AddSingleton(notifications);
        services.AddSingleton<TimeProvider>(clock);
        services.AddTransient<ICommandDispatcher, CommandDispatcher>();
        services.AddTransient<IQueryDispatcher, QueryDispatcher>();
        services.AddTransient<ICqrsBroker, CqrsBroker>();
        services.AddTransient<ICommandHandler<ResultCommand, int>, ResultCommandHandler>();
        services.AddTransient<INotificationHandler<ResultNotification>, ResultNotificationHandler>();
        services.AddCqrsSagas<ResultSaga>();
        await using var provider = services.BuildServiceProvider();

        // Act
        await provider.GetRequiredService<ICqrsBroker>()
            .PublishAsync(new ResultStarted("result-1"), TestContext!.CancellationToken).ConfigureAwait(false);

        // Assert: both effects ran and the command result was captured by its handler.
        MSTestAssertions.That(() => results.Should().Equal([42]));
        MSTestAssertions.That(() => notifications.Should().Equal(["notify:result-1"]));
    }

    private static InMemorySagaStore CreateStore(TestClock clock) {
        var serializer = new JsonMessageSerializer(Options.Create(new JsonMessageSerializerOptions()));

        return new InMemorySagaStore(serializer, clock);
    }

    private static IServiceCollection Build(InMemorySagaStore store, TestClock clock, List<string> log, List<int> results) {
        var services = new ServiceCollection();
        services.AddSingleton(log);
        services.AddSingleton(results);
        services.AddSingleton<TimeProvider>(clock);
        services.AddSingleton<ISagaStore>(store);
        services.AddTransient<ICommandDispatcher, CommandDispatcher>();
        services.AddTransient<IQueryDispatcher, QueryDispatcher>();
        services.AddTransient<ICqrsBroker, CqrsBroker>();
        services.AddTransient<ICommandHandler<ReserveStock>, FlakyReserveStockHandler>();
        services.AddTransient<ICommandHandler<ShipOrder>, ShipOrderHandler>();
        services.AddCqrsSagas<OrderSaga>(static options => options.DispatchEffectsImmediately = false);

        return services;
    }

    private sealed class FlakyCommandState {
        internal int FailuresRemaining { get; set; }
    }

    private sealed class FlakyReserveStockHandler(List<string> log, FlakyCommandState? state = null) : ICommandHandler<ReserveStock> {
        public Task<Unit> HandleAsync(ReserveStock command, CancellationToken cancellationToken) {
            if(state is { FailuresRemaining: > 0 }) {
                state.FailuresRemaining--;

                throw new InvalidOperationException("reserve failed");
            }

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

    public sealed class ResultSagaState : ISagaState {
        public string CurrentState { get; set; } = string.Empty;
    }

    public enum ResultEvent {
        Started = 0,
    }

    public sealed record ResultStarted(string Id) : INotification;

    public sealed record ResultCommand(string Id) : ICommand<int>;

    public sealed record ResultNotification(string Id) : INotification;

    public sealed class ResultSaga : SagaStateMachine<ResultSagaState, ResultEvent> {
        protected override void Configure() {
            Initially("Waiting");

            Correlate<ResultStarted>(ResultEvent.Started, static message => message.Id)
                .Initially()
                .TransitionTo("Done")
                .Publish<ResultCommand, int>(static (_, message) => new ResultCommand(message.Id))
                .PublishNotification(static (_, message) => new ResultNotification(message.Id));
        }
    }

    private sealed class ResultCommandHandler(List<int> results) : ICommandHandler<ResultCommand, int> {
        public Task<int> HandleAsync(ResultCommand command, CancellationToken cancellationToken) {
            results.Add(42);

            return Task.FromResult(42);
        }
    }

    private sealed class ResultNotificationHandler(List<string> notifications) : INotificationHandler<ResultNotification> {
        public Task HandleAsync(ResultNotification notification, CancellationToken cancellationToken) {
            notifications.Add($"notify:{notification.Id}");

            return Task.CompletedTask;
        }
    }
}
