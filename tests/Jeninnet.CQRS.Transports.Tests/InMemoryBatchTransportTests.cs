//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//
namespace Jeninnet.CQRS.Transports.Tests;

/// <summary>
/// In-memory batch delivery: the shared batch contract plus cancellation, dead-lettering, mixed
/// single/batch consumers, validation, and registration.
/// </summary>
[TestClass]
public sealed class InMemoryBatchTransportTests : TransportBatchContractTests {
    /// <inheritdoc />
    protected override Task<IMessageTransport> CreateTransportAsync(IMessageSerializer serializer, IMessageTransportHandler handler) =>
        Task.FromResult<IMessageTransport>(new InMemoryTransport(
            serializer,
            [handler],
            new TransportNamingConvention()));

    [TestMethod]
    public async Task CancelledSend_IsNotQueuedAsync() {
        var probe = new TransportBatchProbe(new BatchReceiveOptions {
            MaxBatchSize = 4,
            BatchTimeout = TimeSpan.FromMilliseconds(100),
        });
        var transport = CreateTransport(probe);
        await transport.StartAsync().ConfigureAwait(false);

        try {
            using var canceled = new CancellationTokenSource();
            canceled.Cancel();

            var thrown = await CaptureAsync(() => transport.SendAsync(
                new TransportContractMessage("cancelled", 1),
                cancellationToken: canceled.Token)).ConfigureAwait(false);
            await Task.Delay(150).ConfigureAwait(false);

            MSTestAssertions.That(() => thrown.Should().BeAssignableTo<OperationCanceledException>());
            MSTestAssertions.That(() => probe.Received.Should().BeEmpty());
        }
        finally {
            await transport.DisposeAsync().ConfigureAwait(false);
        }
    }

    [TestMethod]
    public async Task ExhaustedItem_IsRecordedInTheDeadLetterStoreAsync() {
        var options = new BatchReceiveOptions {
            MaxBatchSize = 4,
            BatchTimeout = TimeSpan.FromMilliseconds(100),
            Retry = new EndpointRetryPolicy {
                MaxAttempts = 2,
                Delay = TimeSpan.Zero,
            },
        };
        var handler = new AlwaysFailingBatchHandler(options);
        var deadLetters = new InMemoryDeadLetterStore(Options.Create(new DeadLetterOptions()));
        var transport = new InMemoryTransport(
            CreateSerializer(),
            [new BatchTransportHandler(handler)],
            new TransportNamingConvention(),
            deadLetters: deadLetters);
        await transport.StartAsync().ConfigureAwait(false);

        try {
            await transport.SendAsync(
                new TransportContractMessage("poison", 1),
                new TransportMessageOptions { MessageId = "poison-1" }).ConfigureAwait(false);

            await WaitForAsync(
                async () => (await deadLetters.ListAsync().ConfigureAwait(false)).Count is 1,
                "dead-letter recording").ConfigureAwait(false);

            var entries = await deadLetters.ListAsync().ConfigureAwait(false);

            MSTestAssertions.That(() => handler.Calls.Should().Be(2));
            MSTestAssertions.That(() => entries.Should().HaveCount(1));
            MSTestAssertions.That(() => entries[0].CommandType.Should().Contain(nameof(TransportContractMessage)));
            MSTestAssertions.That(() => entries[0].LastErrorType.Should().Contain(nameof(InvalidOperationException)));
        }
        finally {
            await transport.DisposeAsync().ConfigureAwait(false);
        }
    }

    [TestMethod]
    public async Task Publish_DeliversToBothSingleAndBatchConsumersAsync() {
        var batchProbe = new TransportBatchProbe(new BatchReceiveOptions {
            MaxBatchSize = 4,
            BatchTimeout = TimeSpan.FromMilliseconds(100),
        });
        var singleProbe = new TransportProbe();
        var transport = new InMemoryTransport(
            CreateSerializer(),
            [new BatchTransportHandler(batchProbe), singleProbe],
            new TransportNamingConvention());
        await transport.StartAsync().ConfigureAwait(false);

        try {
            await transport.PublishAsync(new TransportContractMessage("mixed", 1)).ConfigureAwait(false);

            await WaitForAsync(
                () => batchProbe.Received.Count is 1 && singleProbe.Received.Count is 1,
                "mixed publish").ConfigureAwait(false);

            MSTestAssertions.That(() => batchProbe.Received.Single().DeliveryMode.Should().Be(TransportDeliveryMode.Publish));
            MSTestAssertions.That(() => singleProbe.Received.Single().DeliveryMode.Should().Be(TransportDeliveryMode.Publish));
        }
        finally {
            await transport.DisposeAsync().ConfigureAwait(false);
        }
    }

    [TestMethod]
    public async Task InvalidBatchOptions_AreRejectedAtStartAsync() {
        var probe = new TransportBatchProbe(new BatchReceiveOptions {
            MaxBatchSize = 0,
        });
        var transport = CreateTransport(probe);

        var thrown = await CaptureAsync(() => transport.StartAsync()).ConfigureAwait(false);

        MSTestAssertions.That(() => thrown.Should().BeOfType<EndpointConfigurationException>());
        MSTestAssertions.That(() => thrown!.Message.Should().Contain("max batch size"));
    }

    [TestMethod]
    public void AddCqrsBatchConsumer_RegistersTheAdapter() {
        var services = new ServiceCollection();
        services.AddCqrsBatchConsumer<ProbeBatchHandler>();
        using var provider = services.BuildServiceProvider();

        var handler = provider.GetRequiredService<IMessageTransportHandler>();

        MSTestAssertions.That(() => handler.Should().BeOfType<BatchTransportHandler>());
        MSTestAssertions.That(() => handler.Should().BeAssignableTo<IMessageBatchTransportHandler>());
    }

    private static InMemoryTransport CreateTransport(TransportBatchProbe probe) =>
        new(
            CreateSerializer(),
            [new BatchTransportHandler(probe)],
            new TransportNamingConvention());

    private static JsonMessageSerializer CreateSerializer() =>
        new(Options.Create(new JsonMessageSerializerOptions()));

    private static Task WaitForAsync(Func<bool> condition, string what) =>
        WaitForAsync(() => Task.FromResult(condition()), what);

    private static async Task WaitForAsync(Func<Task<bool>> condition, string what) {
        var deadline = Environment.TickCount64 + 10_000;

        while(!await condition().ConfigureAwait(false)) {
            if(Environment.TickCount64 > deadline) {
                break;
            }

            await Task.Delay(25).ConfigureAwait(false);
        }

        var satisfied = await condition().ConfigureAwait(false);
        MSTestAssertions.That(() => satisfied.Should().BeTrue($"timed out waiting for: {what}"));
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

    private sealed class AlwaysFailingBatchHandler(BatchReceiveOptions options) : IMessageBatchTransportHandler {
        private int _calls;

        public BatchReceiveOptions BatchOptions { get; } = options;

        public int Calls => Volatile.Read(ref _calls);

        public Task<TransportBatchResult> HandleBatchAsync(TransportBatch batch, CancellationToken cancellationToken = default) {
            Interlocked.Increment(ref _calls);

            return Task.FromResult(TransportBatchResult.AllFailed(
                batch.Count,
                new InvalidOperationException("The handler rejects every envelope.")));
        }
    }

    private sealed class ProbeBatchHandler : IMessageBatchTransportHandler {
        public BatchReceiveOptions BatchOptions { get; } = new();

        public Task<TransportBatchResult> HandleBatchAsync(TransportBatch batch, CancellationToken cancellationToken = default) =>
            Task.FromResult(TransportBatchResult.AllSucceeded(batch.Count));
    }
}
