//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//

using Jeninnet.CQRS.Transports;

namespace Jeninnet.CQRS.Transport.Nats.Tests;

[TestClass]
public sealed class LifecycleTransportBaseTests {
    [TestMethod]
    public async Task Start_Is_Idempotent_And_Dispose_Stops_Once() {
        await using var transport = new FakeLifecycleTransport();

        await transport.StartAsync(TestContext!.CancellationToken).ConfigureAwait(false);
        await transport.StartAsync(TestContext.CancellationToken).ConfigureAwait(false);
        await transport.StopAsync(TestContext.CancellationToken).ConfigureAwait(false);
        await transport.DisposeAsync().ConfigureAwait(false);
        await transport.DisposeAsync().ConfigureAwait(false);

        MSTestAssertions.That(() => transport.Starts.Should().Be(1));
        MSTestAssertions.That(() => transport.Stops.Should().Be(1));
    }

    [TestMethod]
    public async Task Start_After_Dispose_Throws() {
        var transport = new FakeLifecycleTransport();
        await transport.DisposeAsync().ConfigureAwait(false);

        await Awaiting(() => transport.StartAsync())
            .Should()
            .ThrowAsync<ObjectDisposedException>();
    }

    [TestMethod]
    public async Task Failed_Start_Resets_State_And_Allows_Retry() {
        await using var transport = new FakeLifecycleTransport { FailNextStart = true };

        await Awaiting(() => transport.StartAsync())
            .Should()
            .ThrowAsync<InvalidOperationException>();

        await transport.StartAsync(TestContext!.CancellationToken).ConfigureAwait(false);
        await transport.StopAsync(TestContext.CancellationToken).ConfigureAwait(false);

        MSTestAssertions.That(() => transport.Starts.Should().Be(2));
        MSTestAssertions.That(() => transport.Stops.Should().Be(1));
    }

    [TestMethod]
    public async Task Stop_During_Start_Throws_OperationCanceled() {
        await using var transport = new BlockingStartTransport();

        var start = transport.StartAsync();
        await transport.StartEntered.Task.WaitAsync(TimeSpan.FromSeconds(10)).ConfigureAwait(false);
        await transport.StopAsync(TestContext!.CancellationToken).ConfigureAwait(false);
        transport.Release.TrySetResult();

        await Awaiting(() => start)
            .Should()
            .ThrowAsync<OperationCanceledException>();
    }

    [TestMethod]
    public async Task Faulted_Consumer_Loop_Does_Not_Block_Stop() {
        await using var transport = new FakeLifecycleTransport { FaultLoop = true };

        await transport.StartAsync(TestContext!.CancellationToken).ConfigureAwait(false);
        await transport.StopAsync(TestContext.CancellationToken).ConfigureAwait(false);

        MSTestAssertions.That(() => transport.Stops.Should().Be(1));
    }

    [TestMethod]
    public async Task Handler_Loops_Run_For_Each_Registered_Handler() {
        await using var transport = new FakeLifecycleTransport();
        var handled = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        await transport.StartAsync(TestContext!.CancellationToken).ConfigureAwait(false);
        transport.Handlers(2, () => {
            if(Interlocked.Increment(ref transport.Handled) == 2) {
                handled.TrySetResult();
            }
        });

        await handled.Task.WaitAsync(TimeSpan.FromSeconds(10)).ConfigureAwait(false);
        await transport.StopAsync(TestContext.CancellationToken).ConfigureAwait(false);

        MSTestAssertions.That(() => transport.Handled.Should().Be(2));
    }

    public TestContext? TestContext { get; set; }

    private sealed class FakeLifecycleTransport : LifecycleTransportBase {
        public int Starts { get; private set; }
        public int Stops { get; private set; }
        public int Handled;
        public bool FailNextStart { get; set; }
        public bool FaultLoop { get; init; }

        public override Task StartAsync(CancellationToken cancellationToken = default) =>
            StartLifecycleAsync(StartCoreAsync, cancellationToken);

        public override Task StopAsync(CancellationToken cancellationToken = default) =>
            StopLifecycleAsync(StopCoreAsync, cancellationToken);

        public void Handlers(int count, Action onHandled) {
            var handlers = Enumerable.Range(0, count)
                .Select(static _ => (IMessageTransportHandler)new FakeHandler())
                .ToArray();

            AddHandlerLoops(handlers, (_, _, _) => {
                onHandled();

                return Task.CompletedTask;
            });
        }

        protected override Task ProduceAsync(
            object message,
            Type messageType,
            TransportMessageOptions? options,
            TransportDeliveryMode deliveryMode,
            CancellationToken cancellationToken) =>
            Task.CompletedTask;

        private Task StartCoreAsync(CancellationToken cancellationToken) {
            Starts++;

            if(FailNextStart) {
                FailNextStart = false;
                throw new InvalidOperationException("start failed");
            }

            if(FaultLoop) {
                AddLoop(Task.FromException(new InvalidOperationException("consumer loop failed")));
            }

            AddLoop(Task.Delay(Timeout.Infinite, cancellationToken));

            return Task.CompletedTask;
        }

        private ValueTask StopCoreAsync(CancellationToken cancellationToken) {
            Stops++;

            return default;
        }
    }

    private sealed class BlockingStartTransport : LifecycleTransportBase {
        public TaskCompletionSource StartEntered { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource Release { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public override Task StartAsync(CancellationToken cancellationToken = default) =>
            StartLifecycleAsync(StartCoreAsync, cancellationToken);

        public override Task StopAsync(CancellationToken cancellationToken = default) =>
            StopLifecycleAsync(StopCoreAsync, cancellationToken);

        protected override Task ProduceAsync(
            object message,
            Type messageType,
            TransportMessageOptions? options,
            TransportDeliveryMode deliveryMode,
            CancellationToken cancellationToken) =>
            Task.CompletedTask;

        private async Task StartCoreAsync(CancellationToken cancellationToken) {
            StartEntered.TrySetResult();
            await Release.Task.ConfigureAwait(false);
        }

        private static ValueTask StopCoreAsync(CancellationToken cancellationToken) => default;
    }

    private sealed class FakeHandler : IMessageTransportHandler {
        public Task HandleAsync(TransportEnvelope envelope, CancellationToken cancellationToken = default) =>
            Task.CompletedTask;
    }
}
