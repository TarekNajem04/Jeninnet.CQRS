//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//

namespace Jeninnet.CQRS.Sample.TestHarness;

[TestClass]
public sealed class HarnessSampleTests {
    public TestContext? TestContext { get; set; }

    [TestMethod]
    public async Task Handler_And_Cascading_Dispatches_Are_TrackedAsync() {
        var services = CreateServices();
        services.AddTransient<ICommandHandler<PlaceOrder, string>, PlaceOrderHandler>();
        services.AddTransient<ICommandHandler<ReserveStock, string>, ReserveStockHandler>();
        services.AddCqrsTestHarness();

        await using var host = await services.BuildCqrsTestHostAsync().ConfigureAwait(false);
        var orderId = await host.InvokeAndWaitAsync<PlaceOrder, string>(new PlaceOrder("order-1"), TestContext!.CancellationToken).ConfigureAwait(false);

        MSTestAssertions.That(() => orderId.Should().Be("order-1"));
        MSTestAssertions.That(() => host.Consumed.Single<PlaceOrder>().Id.Should().Be("order-1"));
        MSTestAssertions.That(() => host.Consumed.Single<ReserveStock>().Id.Should().Be("order-1"));
    }

    [TestMethod]
    public async Task Saga_Transitions_And_Follow_Ups_Are_TrackedAsync() {
        var services = CreateServices();
        services.AddCqrsTestHarness();

        await using var host = await services.BuildCqrsTestHostAsync().ConfigureAwait(false);
        using var saga = host.CreateSagaHarness<SampleSagaState, SampleStarted>(new SampleSaga());

        var result = await saga.When(new SampleStarted("saga-1"), TestContext!.CancellationToken).ConfigureAwait(false);

        result.ShouldHaveTransitionedTo("Completed");
        result.ShouldHavePublished<SampleFollowUp>(message => message.Id == "saga-1");
        MSTestAssertions.That(() => host.Sagas.Single<SagaObservationContext>().SagaId.Should().Be("saga-1"));
    }

    private static ServiceCollection CreateServices() {
        var services = new ServiceCollection();
        services.AddSingleton<ICommandDispatcher, CommandDispatcher>();
        services.AddSingleton<IQueryDispatcher, QueryDispatcher>();
        services.AddSingleton<ICqrsBroker, CqrsBroker>();
        return services;
    }
}

public sealed record PlaceOrder(string Id) : ICommand<string>;
public sealed record ReserveStock(string Id) : ICommand<string>;

public sealed class PlaceOrderHandler(ICqrsBroker broker) : ICommandHandler<PlaceOrder, string> {
    public async Task<string> HandleAsync(PlaceOrder command, CancellationToken cancellationToken) {
        await broker.DispatchAsync<ReserveStock, string>(new ReserveStock(command.Id), cancellationToken).ConfigureAwait(false);
        return command.Id;
    }
}

public sealed class ReserveStockHandler : ICommandHandler<ReserveStock, string> {
    public Task<string> HandleAsync(ReserveStock command, CancellationToken cancellationToken) => Task.FromResult(command.Id);
}

public sealed class SampleSagaState : ISagaState {
    public string CurrentState { get; set; } = string.Empty;
    public string Id { get; set; } = string.Empty;
}

public enum SampleEvent {
    Started = 0,
}

public sealed record SampleStarted(string Id) : INotification;
public sealed record SampleFollowUp(string Id) : ICommand;

public sealed class SampleSaga : SagaStateMachine<SampleSagaState, SampleEvent> {
    protected override void Configure() {
        Initially("Completed");

        Correlate<SampleStarted>(SampleEvent.Started, static message => message.Id)
            .Initially()
            .Then(static (state, message) => state.Id = message.Id)
            .TransitionTo("Completed")
            .Completed()
            .Publish(static (state, _) => new SampleFollowUp(state.Id));
    }
}
