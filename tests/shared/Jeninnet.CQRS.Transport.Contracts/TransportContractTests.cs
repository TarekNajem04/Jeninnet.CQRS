//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//
namespace Jeninnet.CQRS.Transport.Contracts;

/// <summary>
/// Reusable contract every <see cref="IMessageTransport"/> must satisfy. Broker packages derive
/// from this class in their own test project; the transport is created unstarted and the suite
/// owns start/stop/dispose.
/// </summary>
/// <remarks>
/// The suite asserts the transport-neutral promises only: envelope metadata and payload survive,
/// send reaches one consumer, publish reaches every consumer, and a stopped transport rejects
/// new messages. Broker-specific behavior (confirms, reconnects, offsets) belongs to the broker
/// package's own tests.
/// </remarks>
public abstract class TransportContractTests {
    /// <summary>Gets or sets the MSTest context (used for cancellation).</summary>
    public TestContext? TestContext { get; set; }

    /// <summary>Creates an unstarted transport wired to <paramref name="handlers"/>.</summary>
    /// <param name="serializer">The serializer the transport must use.</param>
    /// <param name="handlers">The consumer-side handlers registered for this transport.</param>
    protected abstract Task<IMessageTransport> CreateTransportAsync(IMessageSerializer serializer, params IMessageTransportHandler[] handlers);

    /// <summary>Releases broker resources after the suite stops the transport.</summary>
    /// <param name="transport">The transport created by <see cref="CreateTransportAsync"/>.</param>
    protected virtual ValueTask DisposeTransportAsync(IMessageTransport transport) =>
        ValueTask.CompletedTask;

    /// <summary>Envelope metadata and payload survive a send round trip.</summary>
    [TestMethod]
    public async Task Send_RoundTripsTheMessageAndPreservesEnvelopeFieldsAsync() {
        // Arrange
        var serializer = CreateSerializer();
        var probe = new TransportProbe();
        var message = new TransportContractMessage("hello", 42);
        var options = new TransportMessageOptions {
            MessageId = "message-1",
            CorrelationId = "correlation-1",
            CausationId = "causation-1",
            TenantId = "tenant-1",
            PartitionKey = "partition-1",
            MessageVersion = 2,
            Headers = new Dictionary<string, string>(StringComparer.Ordinal) { ["trace"] = "abc-123" },
        };

        // Act
        await RunAsync(serializer, [probe], async (transport, cancellationToken) => {
            await transport.SendAsync(message, options, cancellationToken).ConfigureAwait(false);
            await WaitForAsync(() => probe.Received.Count >= 1, "send delivery").ConfigureAwait(false);
        }).ConfigureAwait(false);

        // Assert
        var envelope = probe.Received.Single();
        var roundTripped = (TransportContractMessage?)serializer.Deserialize(envelope.Payload.Span, typeof(TransportContractMessage));

        MSTestAssertions.That(() => envelope.MessageId.Should().Be("message-1"));
        MSTestAssertions.That(() => envelope.CorrelationId.Should().Be("correlation-1"));
        MSTestAssertions.That(() => envelope.CausationId.Should().Be("causation-1"));
        MSTestAssertions.That(() => envelope.TenantId.Should().Be("tenant-1"));
        MSTestAssertions.That(() => envelope.PartitionKey.Should().Be("partition-1"));
        MSTestAssertions.That(() => envelope.Headers["trace"].Should().Be("abc-123"));
        MSTestAssertions.That(() => envelope.MessageVersion.Should().Be(2));
        MSTestAssertions.That(() => envelope.Headers[TransportHeaders.MessageVersion].Should().Be("2"));
        MSTestAssertions.That(() => envelope.Headers[TransportHeaders.MessageType].Should().Be(envelope.MessageType));
        MSTestAssertions.That(() => envelope.Headers[TransportHeaders.ContentType].Should().Be(serializer.ContentType));
        MSTestAssertions.That(() => string.IsNullOrWhiteSpace(envelope.ContentType).Should().BeFalse());
        MSTestAssertions.That(() => (envelope.Timestamp == default).Should().BeFalse());
        MSTestAssertions.That(() => envelope.DeliveryMode.Should().Be(TransportDeliveryMode.Send));
        MSTestAssertions.That(() => envelope.MessageType.Should().Contain(nameof(TransportContractMessage)));
        MSTestAssertions.That(() => string.IsNullOrWhiteSpace(envelope.Topology.Exchange).Should().BeFalse());
        MSTestAssertions.That(() => string.IsNullOrWhiteSpace(envelope.Topology.Queue).Should().BeFalse());
        MSTestAssertions.That(() => string.IsNullOrWhiteSpace(envelope.Topology.Topic).Should().BeFalse());
        MSTestAssertions.That(() => string.IsNullOrWhiteSpace(envelope.Topology.RoutingKey).Should().BeFalse());
        MSTestAssertions.That(() => roundTripped.Should().Be(message));
    }

    /// <summary>An active W3C trace context is written to the envelope headers.</summary>
    [TestMethod]
    [DoNotParallelize]
    public async Task Publish_CarriesTheCurrentW3cTraceContextAsync() {
        // Arrange
        var serializer = CreateSerializer();
        var probe = new TransportProbe();
        using var source = new ActivitySource("Jeninnet.CQRS.Transport.Contracts.Trace");
        using var listener = new ActivityListener {
            ShouldListenTo = candidate => string.Equals(candidate.Name, source.Name, StringComparison.Ordinal),
            Sample = static (ref _) => ActivitySamplingResult.AllData,
        };
        ActivitySource.AddActivityListener(listener);
        using var producer = source.StartActivity("producer")!;
        producer.SetBaggage("tenant", "acme");

        // Act
        await RunAsync(serializer, [probe], async (transport, cancellationToken) => {
            await transport.PublishAsync(new TransportContractMessage("traced", 3), cancellationToken: cancellationToken).ConfigureAwait(false);
            await WaitForAsync(() => probe.Received.Count >= 1, "trace propagation").ConfigureAwait(false);
        }).ConfigureAwait(false);

        // Assert
        var envelope = probe.Received.Single();
        MSTestAssertions.That(() => envelope.Headers[TransportHeaders.TraceParent].Should().Be(producer.Id));
        MSTestAssertions.That(() => envelope.Headers[TransportHeaders.Baggage].Should().Be("tenant=acme"));
    }

    /// <summary>Publish fans out to every registered consumer.</summary>
    [TestMethod]
    public async Task Publish_ReachesEveryConsumerAsync() {
        // Arrange
        var serializer = CreateSerializer();
        var first = new TransportProbe();
        var second = new TransportProbe();

        // Act
        await RunAsync(serializer, [first, second], async (transport, cancellationToken) => {
            await transport.PublishAsync(new TransportContractMessage("fan-out", 7), cancellationToken: cancellationToken).ConfigureAwait(false);
            await WaitForAsync(() => first.Received.Count >= 1 && second.Received.Count >= 1, "publish fan-out").ConfigureAwait(false);
        }).ConfigureAwait(false);

        // Assert
        MSTestAssertions.That(() => first.Received.Should().HaveCount(1));
        MSTestAssertions.That(() => second.Received.Should().HaveCount(1));
        MSTestAssertions.That(() => first.Received[0].DeliveryMode.Should().Be(TransportDeliveryMode.Publish));
        MSTestAssertions.That(() => second.Received[0].DeliveryMode.Should().Be(TransportDeliveryMode.Publish));
    }

    /// <summary>Send is point-to-point: exactly one consumer receives it.</summary>
    [TestMethod]
    public async Task Send_ReachesOnlyOneConsumerAsync() {
        // Arrange
        var serializer = CreateSerializer();
        var first = new TransportProbe();
        var second = new TransportProbe();

        // Act
        await RunAsync(serializer, [first, second], async (transport, cancellationToken) => {
            await transport.SendAsync(new TransportContractMessage("one", 1), cancellationToken: cancellationToken).ConfigureAwait(false);
            await WaitForAsync(() => first.Received.Count + second.Received.Count >= 1, "point-to-point delivery").ConfigureAwait(false);
            await Task.Delay(300, cancellationToken).ConfigureAwait(false);
        }).ConfigureAwait(false);

        // Assert: one delivery, then verify no second consumer received it.
        MSTestAssertions.That(() => (first.Received.Count + second.Received.Count).Should().Be(1));
    }

    /// <summary>A stopped transport rejects new messages instead of dropping them silently.</summary>
    [TestMethod]
    public async Task Stop_RejectsNewMessagesAsync() {
        // Arrange
        var serializer = CreateSerializer();
        var probe = new TransportProbe();
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        var transport = await CreateTransportAsync(serializer, probe).ConfigureAwait(false);
        await transport.StartAsync(timeout.Token).ConfigureAwait(false);

        try {
            // Act
            await transport.StopAsync(timeout.Token).ConfigureAwait(false);
            var thrown = await CaptureAsync(() => transport.SendAsync(new TransportContractMessage("late", 0), cancellationToken: timeout.Token)).ConfigureAwait(false);

            // Assert
            MSTestAssertions.That(() => thrown.Should().NotBeNull());
            MSTestAssertions.That(() => probe.Received.Should().BeEmpty());
        }
        finally {
            await DisposeTransportAsync(transport).ConfigureAwait(false);
        }
    }

    /// <summary>
    /// Stopping the transport cancels an in-flight consume handler. Outbound-only transports opt
    /// out through <see cref="CancelsInFlightHandlersOnStop"/>.
    /// </summary>
    [TestMethod]
    public async Task Stop_CancelsTheInFlightHandlerAsync() {
        if(!CancelsInFlightHandlersOnStop) {
            MSTestAssertions.That(() => throw new AssertInconclusiveException("This transport has no consume loop to cancel."));

            return;
        }

        // Arrange
        var serializer = CreateSerializer();
        var probe = new CancellingTransportProbe();
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        var transport = await CreateTransportAsync(serializer, probe).ConfigureAwait(false);
        await transport.StartAsync(timeout.Token).ConfigureAwait(false);

        try {
            // Act: deliver a message whose handler blocks until cancellation.
            await transport.PublishAsync(new TransportContractMessage("slow", 1), cancellationToken: timeout.Token).ConfigureAwait(false);
            await probe.Started.WaitAsync(timeout.Token).ConfigureAwait(false);
            await transport.StopAsync(timeout.Token).ConfigureAwait(false);

            // Assert
            await probe.Cancelled.WaitAsync(timeout.Token).ConfigureAwait(false);
        }
        finally {
            await DisposeTransportAsync(transport).ConfigureAwait(false);
        }
    }

    /// <summary>Gets a value indicating whether the transport cancels handlers on stop.</summary>
    protected virtual bool CancelsInFlightHandlersOnStop => true;

    /// <summary>
    /// Gets a value indicating whether a failed handler is redelivered by the transport or broker.
    /// Outbound-only and ephemeral transports opt out; broker-backed adapters enable this test.
    /// </summary>
    protected virtual bool RedeliversFailedHandlers => false;

    /// <summary>Gets a value indicating whether completion failure can be injected for this transport.</summary>
    protected virtual bool SupportsCompletionFailureInjection => false;

    /// <summary>Gets a value indicating whether a short-lease transport can be created for this transport.</summary>
    protected virtual bool SupportsLongHandlerLeaseRenewal => false;

    /// <summary>Creates a transport whose completion is driven by <paramref name="faults"/>.</summary>
    /// <param name="serializer">The serializer.</param>
    /// <param name="handlers">The consumer handlers.</param>
    /// <param name="faults">The completion fault seam.</param>
    /// <returns>The transport under test.</returns>
    protected virtual IMessageTransport CreateCompletionFailureTransport(
        IMessageSerializer serializer,
        IMessageTransportHandler[] handlers,
        ITransportFaultInjector faults) =>
        throw new NotSupportedException("This transport does not expose a completion fault seam.");

    /// <summary>Creates a transport with a lease short enough to expose stale-lease duplicates.</summary>
    /// <param name="serializer">The serializer.</param>
    /// <param name="handlers">The consumer handlers.</param>
    /// <returns>The transport under test.</returns>
    protected virtual IMessageTransport CreateShortLeaseTransport(
        IMessageSerializer serializer,
        IMessageTransportHandler[] handlers) =>
        throw new NotSupportedException("This transport does not expose a short-lease factory.");

    /// <summary>
    /// A completion failure must redeliver an already-handled message instead of losing it or
    /// treating it as a handler failure.
    /// </summary>
    [TestMethod]
    public async Task CompletionFailure_IsRedeliveredAsync() {
        if(!SupportsCompletionFailureInjection) {
            MSTestAssertions.That(() => throw new AssertInconclusiveException("This transport does not expose a completion fault seam."));

            return;
        }

        // Arrange
        var serializer = CreateSerializer();
        var probe = new CountingProbe(completeAfter: 2);
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(90));
        var transport = CreateCompletionFailureTransport(serializer, [probe], new FailOnceCompletionFaults());
        await transport.StartAsync(timeout.Token).ConfigureAwait(false);

        try {
            // Act
            await transport.PublishAsync(new TransportContractMessage("completion", 1), cancellationToken: timeout.Token).ConfigureAwait(false);
            await probe.Completed.WaitAsync(timeout.Token).ConfigureAwait(false);

            // Assert
            MSTestAssertions.That(() => probe.Attempts.Should().BeGreaterThanOrEqualTo(2));
        }
        finally {
            await DisposeTransportAsync(transport).ConfigureAwait(false);
        }
    }

    /// <summary>
    /// A handler longer than the lease must not be redelivered while the lease-renewal heartbeat
    /// keeps the row alive.
    /// </summary>
    [TestMethod]
    public async Task LongHandler_IsNotRedeliveredWhileTheLeaseRenewsAsync() {
        if(!SupportsLongHandlerLeaseRenewal) {
            MSTestAssertions.That(() => throw new AssertInconclusiveException("This transport does not expose a short-lease factory."));

            return;
        }

        // Arrange
        var serializer = CreateSerializer();
        var probe = new LongRunningProbe(TimeSpan.FromSeconds(3));
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        var transport = CreateShortLeaseTransport(serializer, [probe]);
        await transport.StartAsync(timeout.Token).ConfigureAwait(false);

        try {
            // Act
            await transport.PublishAsync(new TransportContractMessage("long", 1), cancellationToken: timeout.Token).ConfigureAwait(false);
            await probe.Completed.WaitAsync(timeout.Token).ConfigureAwait(false);
            await Task.Delay(TimeSpan.FromSeconds(4), timeout.Token).ConfigureAwait(false);

            // Assert: the lease was renewed, so the row was not re-leased a second time.
            MSTestAssertions.That(() => probe.Attempts.Should().Be(1));
        }
        finally {
            await DisposeTransportAsync(transport).ConfigureAwait(false);
        }
    }

    /// <summary>
    /// A handler failure must not lose the delivery: the transport or broker redelivers it and the
    /// second attempt can succeed.
    /// </summary>
    [TestMethod]
    public async Task HandlerFailure_IsRedeliveredAsync() {
        if(!RedeliversFailedHandlers) {
            MSTestAssertions.That(() => throw new AssertInconclusiveException("This transport does not redeliver failed handlers."));

            return;
        }

        // Arrange
        var serializer = CreateSerializer();
        var probe = new FailOnceProbe();

        // Act
        await RunAsync(serializer, [probe], async (transport, cancellationToken) => {
            await transport.PublishAsync(new TransportContractMessage("retry-me", 1), cancellationToken: cancellationToken).ConfigureAwait(false);
            await probe.Redelivered.WaitAsync(TimeSpan.FromSeconds(90), cancellationToken).ConfigureAwait(false);
        }).ConfigureAwait(false);

        // Assert
        MSTestAssertions.That(() => probe.Attempts.Should().BeGreaterThanOrEqualTo(2));
    }

    /// <summary>Lifecycle calls are idempotent.</summary>
    [TestMethod]
    public async Task StartAndStop_AreIdempotentAsync() {
        // Arrange
        var serializer = CreateSerializer();
        var probe = new TransportProbe();
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        var transport = await CreateTransportAsync(serializer, probe).ConfigureAwait(false);

        try {
            // Act
            await transport.StartAsync(timeout.Token).ConfigureAwait(false);
            await transport.StartAsync(timeout.Token).ConfigureAwait(false);
            await transport.SendAsync(new TransportContractMessage("once", 1), cancellationToken: timeout.Token).ConfigureAwait(false);
            await WaitForAsync(() => probe.Received.Count >= 1, "lifecycle delivery").ConfigureAwait(false);
            await transport.StopAsync(timeout.Token).ConfigureAwait(false);
            await transport.StopAsync(timeout.Token).ConfigureAwait(false);

            // Assert
            MSTestAssertions.That(() => probe.Received.Should().HaveCount(1));
        }
        finally {
            await DisposeTransportAsync(transport).ConfigureAwait(false);
        }
    }

    private sealed class CountingProbe : IMessageTransportHandler {
        private readonly Lock _sync = new();
        private readonly TaskCompletionSource _completed = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly int _completeAfter;
        private int _attempts;

        public CountingProbe(int completeAfter) => _completeAfter = completeAfter;

        public int Attempts {
            get {
                lock(_sync) {
                    return _attempts;
                }
            }
        }

        public Task Completed => _completed.Task;

        public Task HandleAsync(TransportEnvelope envelope, CancellationToken cancellationToken = default) {
            int attempt;

            lock(_sync) {
                attempt = ++_attempts;
            }

            if(attempt >= _completeAfter) {
                _completed.TrySetResult();
            }

            return Task.CompletedTask;
        }
    }

    private sealed class LongRunningProbe : IMessageTransportHandler {
        private readonly Lock _sync = new();
        private readonly TaskCompletionSource _completed = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly TimeSpan _duration;
        private int _attempts;

        public LongRunningProbe(TimeSpan duration) => _duration = duration;

        public int Attempts {
            get {
                lock(_sync) {
                    return _attempts;
                }
            }
        }

        public Task Completed => _completed.Task;

        public async Task HandleAsync(TransportEnvelope envelope, CancellationToken cancellationToken = default) {
            int attempt;

            lock(_sync) {
                attempt = ++_attempts;
            }

            if(attempt == 1) {
                await Task.Delay(_duration, cancellationToken).ConfigureAwait(false);
                _completed.TrySetResult();
            }
        }
    }

    private sealed class FailOnceProbe : IMessageTransportHandler {
        private readonly Lock _sync = new();
        private readonly TaskCompletionSource _redelivered = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private int _attempts;

        public int Attempts {
            get {
                lock(_sync) {
                    return _attempts;
                }
            }
        }

        public Task Redelivered => _redelivered.Task;

        public Task HandleAsync(TransportEnvelope envelope, CancellationToken cancellationToken = default) {
            int attempt;

            lock(_sync) {
                attempt = ++_attempts;
            }

            if(attempt == 1) {
                throw new InvalidOperationException("The first delivery always fails.");
            }

            _redelivered.TrySetResult();

            return Task.CompletedTask;
        }
    }

    private sealed class CancellingTransportProbe : IMessageTransportHandler {
        private readonly TaskCompletionSource _started = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly TaskCompletionSource _cancelled = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public Task Started => _started.Task;

        public Task Cancelled => _cancelled.Task;

        public async Task HandleAsync(TransportEnvelope envelope, CancellationToken cancellationToken = default) {
            _started.TrySetResult();

            try {
                await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken).ConfigureAwait(false);
            }
            catch(OperationCanceledException) {
                _cancelled.TrySetResult();

                throw;
            }
        }
    }

    private static JsonMessageSerializer CreateSerializer() =>
        new(Options.Create(new JsonMessageSerializerOptions()));

    private async Task RunAsync(IMessageSerializer serializer, IMessageTransportHandler[] handlers, Func<IMessageTransport, CancellationToken, Task> body) {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        var transport = await CreateTransportAsync(serializer, handlers).ConfigureAwait(false);
        await transport.StartAsync(timeout.Token).ConfigureAwait(false);

        try {
            await body(transport, timeout.Token).ConfigureAwait(false);
        }
        finally {
            try {
                await transport.StopAsync(CancellationToken.None).ConfigureAwait(false);
            }
            finally {
                await DisposeTransportAsync(transport).ConfigureAwait(false);
            }
        }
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

    private static async Task WaitForAsync(Func<bool> condition, string what) {
        var deadline = Environment.TickCount64 + 15_000;

        while(!condition()) {
            if(Environment.TickCount64 > deadline) {
                break;
            }

            await Task.Delay(50).ConfigureAwait(false);
        }

        MSTestAssertions.That(() => condition().Should().BeTrue($"timed out waiting for: {what}"));
    }
}
