//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//

namespace Jeninnet.CQRS.Tests;

[TestClass]
public sealed class CqrsTestHarnessTests {
    [TestMethod]
    public async Task InvokeAndWaitAsync_Records_Handled_Command() {
        var services = CreateServices();
        services.AddCqrsTestHarness();
        await using var harness = await services.BuildCqrsTestHostAsync().ConfigureAwait(false);

        var result = await harness.InvokeAndWaitAsync<PingCommand, string>(new PingCommand("hi")).ConfigureAwait(false);

        MSTestAssertions.That(() => result.Should().Be("hi"));
        MSTestAssertions.That(() => harness.Consumed.Single<PingCommand>().Value.Should().Be("hi"));
    }

    [TestMethod]
    public async Task InvokeAndWaitAsync_Tracks_Cascading_Dispatches() {
        var services = CreateServices();
        services.AddTransient<ICommandHandler<OuterCommand, string>, OuterHandler>();
        services.AddTransient<ICommandHandler<InnerCommand, string>, InnerHandler>();
        services.AddCqrsTestHarness();

        await using var harness = await services.BuildCqrsTestHostAsync().ConfigureAwait(false);
        await harness.InvokeAndWaitAsync<OuterCommand, string>(new OuterCommand("outer")).ConfigureAwait(false);

        MSTestAssertions.That(() => harness.Consumed.OfType<OuterCommand>().Should().HaveCount(1));
        MSTestAssertions.That(() => harness.Consumed.OfType<InnerCommand>().Should().HaveCount(1));
    }

    [TestMethod]
    public async Task PublishAndWaitAsync_Records_Published_Notification() {
        var services = CreateServices();
        services.AddCqrsTestHarness();
        await using var harness = await services.BuildCqrsTestHostAsync().ConfigureAwait(false);

        await harness.PublishAndWaitAsync(new PingNotification("published")).ConfigureAwait(false);

        MSTestAssertions.That(() => harness.Published.Single<PingNotification>().Value.Should().Be("published"));
    }

    [TestMethod]
    public async Task Sent_Records_InMemoryTransport_Send() {
        var services = CreateServices();
        services.AddCqrsTestHarness();

        await using var harness = await services.BuildCqrsTestHostAsync().ConfigureAwait(false);
        var transport = harness.GetRequiredService<IMessageTransport>();
        await transport.SendAsync(new PingMessage("sent"), typeof(PingMessage)).ConfigureAwait(false);

        MSTestAssertions.That(() => harness.Sent.Single<PingMessage>().Value.Should().Be("sent"));
    }

    [TestMethod]
    public async Task Scheduled_Records_Scheduler_Call() {
        var services = CreateServices();
        services.AddSingleton<IMessageScheduler, FakeScheduler>();
        services.AddCqrsTestHarness();

        await using var harness = await services.BuildCqrsTestHostAsync().ConfigureAwait(false);
        var scheduler = harness.GetRequiredService<IMessageScheduler>();
        await scheduler.ScheduleAsync(new PingMessage("scheduled"), TimeSpan.Zero).ConfigureAwait(false);

        MSTestAssertions.That(() => harness.Scheduled.Single<PingMessage>().Value.Should().Be("scheduled"));
    }

    [TestMethod]
    public async Task Sagas_Records_Observed_Transition() {
        var services = CreateServices();
        services.AddCqrsTestHarness();

        await using var harness = await services.BuildCqrsTestHostAsync().ConfigureAwait(false);
        var observer = harness.GetRequiredService<ISagaObserver>();
        await observer.OnSagaTransitionAsync(new SagaObservationContext(
            "saga-1",
            typeof(PingMessage),
            typeof(PingMessage),
            "Active",
            SagaDispatchStatus.Transitioned)).ConfigureAwait(false);

        MSTestAssertions.That(() => harness.Sagas.Single<SagaObservationContext>().SagaId.Should().Be("saga-1"));
    }

    [TestMethod]
    public async Task BatchConsumer_ReceivesABoundedBatchFromTheHarnessTransportAsync() {
        var services = CreateServices();
        services.AddCqrsTestHarness();
        services.AddCqrsBatchConsumer<HarnessBatchHandler>();

        await using var harness = await services.BuildCqrsTestHostAsync().ConfigureAwait(false);
        var transport = harness.GetRequiredService<IMessageTransport>();
        var handler = harness.GetRequiredService<HarnessBatchHandler>();
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));

        await transport.SendAsync(
            new PingMessage("batch-1"),
            new TransportMessageOptions { MessageId = "batch-1" },
            timeout.Token).ConfigureAwait(false);
        await transport.SendAsync(
            new PingMessage("batch-2"),
            new TransportMessageOptions { MessageId = "batch-2" },
            timeout.Token).ConfigureAwait(false);

        var batch = await handler.NextBatch.WaitAsync(timeout.Token).ConfigureAwait(false);
        var ids = batch.Envelopes.Select(static envelope => envelope.MessageId).ToList();

        MSTestAssertions.That(() => ids.Should().Equal("batch-1", "batch-2"));
    }

    [TestMethod]
    public async Task WaitForIdleAsync_Timeout_Reports_Pending_Work() {
        var services = CreateServices();
        services.AddCqrsTestHarness(options => {
            options.Timeout = TimeSpan.FromMilliseconds(150);
            options.IdleDelay = TimeSpan.FromMilliseconds(10);
            options.PollInterval = TimeSpan.FromMilliseconds(10);
        });

        await using var harness = await services.BuildCqrsTestHostAsync().ConfigureAwait(false);
        var broker = (TestCqrsBroker)harness.GetRequiredService<ICqrsBroker>();
        broker.Begin();
        try {
            var exception = await CaptureAsync(() => harness.WaitForIdleAsync()).ConfigureAwait(false);
            MSTestAssertions.That(() => exception.Should().BeOfType<TimeoutException>());
            MSTestAssertions.That(() => exception!.Message.Should().Contain("Pending=1"));
            MSTestAssertions.That(() => exception!.Message.Should().Contain("Consumed=["));
        }
        finally {
            broker.End();
        }
    }

    private static ServiceCollection CreateServices() {
        var services = new ServiceCollection();
        services.AddSingleton<ICommandDispatcher, CommandDispatcher>();
        services.AddSingleton<IQueryDispatcher, QueryDispatcher>();
        services.AddSingleton<ICqrsBroker, CqrsBroker>();
        services.AddTransient<ICommandHandler<PingCommand, string>, PingHandler>();
        services.AddOptions<NotificationPublishOptions>();
        services.AddSingleton<INotificationPublisher, DefaultNotificationPublisher>();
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

    public sealed record PingCommand(string Value) : ICommand<string>;
    public sealed record PingMessage(string Value);
    public sealed record PingNotification(string Value) : INotification;
    public sealed record OuterCommand(string Value) : ICommand<string>;
    public sealed record InnerCommand(string Value) : ICommand<string>;

    public sealed class PingHandler : ICommandHandler<PingCommand, string> {
        public Task<string> HandleAsync(PingCommand command, CancellationToken cancellationToken) => Task.FromResult(command.Value);
    }

    public sealed class InnerHandler : ICommandHandler<InnerCommand, string> {
        public Task<string> HandleAsync(InnerCommand command, CancellationToken cancellationToken) => Task.FromResult(command.Value);
    }

    public sealed class OuterHandler(ICqrsBroker broker) : ICommandHandler<OuterCommand, string> {
        public async Task<string> HandleAsync(OuterCommand command, CancellationToken cancellationToken) =>
            await broker.DispatchAsync<InnerCommand, string>(new InnerCommand(command.Value), cancellationToken).ConfigureAwait(false);
    }

    public sealed class HarnessBatchHandler : IMessageBatchTransportHandler {
        private readonly TaskCompletionSource<TransportBatch> _batch = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public BatchReceiveOptions BatchOptions { get; } = new() {
            MaxBatchSize = 2,
            BatchTimeout = TimeSpan.FromSeconds(5),
        };

        public Task<TransportBatch> NextBatch => _batch.Task;

        public Task<TransportBatchResult> HandleBatchAsync(TransportBatch batch, CancellationToken cancellationToken = default) {
            _batch.TrySetResult(batch);

            return Task.FromResult(TransportBatchResult.AllSucceeded(batch.Count));
        }
    }

    private sealed class FakeScheduler : IMessageScheduler {
        public Task<string> ScheduleAsync<TMessage>(TMessage message, TimeSpan delay, ScheduledMessageOptions? options = null, CancellationToken cancellationToken = default) => Task.FromResult("scheduled");
        public Task<string> ScheduleAtAsync<TMessage>(TMessage message, DateTimeOffset dueUtc, ScheduledMessageOptions? options = null, CancellationToken cancellationToken = default) => Task.FromResult("scheduled-at");
        public Task<string> ScheduleRecurringAsync<TMessage>(TMessage message, CronExpression cron, string key, ScheduledMessageOptions? options = null, CancellationToken cancellationToken = default) => Task.FromResult(key);
        public Task<bool> CancelAsync(string key, CancellationToken cancellationToken = default) => Task.FromResult(false);
    }
}
