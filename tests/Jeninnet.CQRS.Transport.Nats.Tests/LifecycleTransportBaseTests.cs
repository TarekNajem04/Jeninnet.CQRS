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

    public TestContext? TestContext { get; set; }

    private sealed class FakeLifecycleTransport : LifecycleTransportBase {
        public int Starts { get; private set; }
        public int Stops { get; private set; }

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

        private Task StartCoreAsync(CancellationToken cancellationToken) {
            Starts++;
            AddLoop(Task.Delay(Timeout.Infinite, cancellationToken));

            return Task.CompletedTask;
        }

        private ValueTask StopCoreAsync(CancellationToken cancellationToken) {
            Stops++;

            return default;
        }
    }
}
