//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//
namespace Jeninnet.CQRS.Transport.Contracts;

/// <summary>
/// Reusable contract for transports that deliver bounded batches. A derived suite creates one
/// unstarted transport wired to the supplied handler; the suite owns start, stop, and disposal.
/// </summary>
/// <remarks>
/// The suite asserts transport-neutral promises: delivery order is stable, a batch never exceeds
/// the declared maximum, and a failed item does not cause the successful prefix of the batch to be
/// replayed. Provider-specific acknowledgement behavior belongs to the broker package's own tests.
/// </remarks>
public abstract class TransportBatchContractTests {
    /// <summary>Gets or sets the MSTest context (used for cancellation).</summary>
    public TestContext? TestContext { get; set; }

    /// <summary>Creates an unstarted transport wired to <paramref name="handler"/>.</summary>
    /// <param name="serializer">The serializer the transport must use.</param>
    /// <param name="handler">The batch handler adapter the transport must deliver to.</param>
    protected abstract Task<IMessageTransport> CreateTransportAsync(IMessageSerializer serializer, IMessageTransportHandler handler);

    /// <summary>Releases broker resources after the suite stops the transport.</summary>
    /// <param name="transport">The transport created by <see cref="CreateTransportAsync"/>.</param>
    protected virtual ValueTask DisposeTransportAsync(IMessageTransport transport) =>
        ValueTask.CompletedTask;

    /// <summary>Every envelope is delivered once, in the order the transport accepted it.</summary>
    [TestMethod]
    public async Task Batch_DeliversEveryEnvelopeOnceInStableOrderAsync() {
        var probe = new TransportBatchProbe(new BatchReceiveOptions {
            MaxBatchSize = 5,
            BatchTimeout = TimeSpan.FromSeconds(1),
        });

        await RunAsync(probe, async (transport, cancellationToken) => {
            for(var index = 0; index < 5; index++) {
                await transport.SendAsync(
                    new TransportContractMessage($"ordered-{index}", index),
                    new TransportMessageOptions {
                        MessageId = $"ordered-{index}",
                        PartitionKey = "batch-order",
                    },
                    cancellationToken).ConfigureAwait(false);
            }

            await WaitForAsync(() => probe.Received.Count >= 5, "ordered batch delivery").ConfigureAwait(false);
        }).ConfigureAwait(false);

        var ids = probe.Received.Select(static envelope => envelope.MessageId).ToList();

        MSTestAssertions.That(() => ids.Should().Equal(
            "ordered-0",
            "ordered-1",
            "ordered-2",
            "ordered-3",
            "ordered-4"));
        MSTestAssertions.That(() => probe.Batches.Should().NotBeEmpty());
        MSTestAssertions.That(() => probe.Batches.All(static batch => batch.Count <= 5).Should().BeTrue());
    }

    /// <summary>The transport never hands a handler more envelopes than the declared maximum.</summary>
    [TestMethod]
    public async Task Batch_NeverExceedsTheConfiguredMaximumAsync() {
        var probe = new TransportBatchProbe(new BatchReceiveOptions {
            MaxBatchSize = 2,
            BatchTimeout = TimeSpan.FromMilliseconds(500),
        });

        await RunAsync(probe, async (transport, cancellationToken) => {
            for(var index = 0; index < 7; index++) {
                await transport.PublishAsync(
                    new TransportContractMessage($"bounded-{index}", index),
                    new TransportMessageOptions {
                        MessageId = $"bounded-{index}",
                        PartitionKey = "batch-bounded",
                    },
                    cancellationToken).ConfigureAwait(false);
            }

            await WaitForAsync(() => probe.Received.Count >= 7, "bounded batch delivery").ConfigureAwait(false);
        }).ConfigureAwait(false);

        var ids = probe.Received.Select(static envelope => envelope.MessageId).ToList();

        MSTestAssertions.That(() => ids.Should().Equal(Enumerable.Range(0, 7).Select(index => $"bounded-{index}")));
        MSTestAssertions.That(() => probe.Batches.All(static batch => batch.Count is > 0 and <= 2).Should().BeTrue());
    }

    /// <summary>
    /// A failed item is retried, while envelopes that succeeded before it are not replayed. Kafka
    /// cannot acknowledge past a hole, so later items in the same partition may replay as well.
    /// </summary>
    [TestMethod]
    public async Task PartialFailure_RetriesTheFailedItemWithoutReplayingTheSuccessfulPrefixAsync() {
        var probe = new TransportBatchProbe(new BatchReceiveOptions {
            MaxBatchSize = 8,
            BatchTimeout = TimeSpan.FromMilliseconds(500),
            Retry = new EndpointRetryPolicy {
                MaxAttempts = 2,
                Delay = TimeSpan.Zero,
            },
        }) {
            FailOnceWhen = static envelope => string.Equals(envelope.MessageId, "partial-2", StringComparison.Ordinal),
        };

        await RunAsync(probe, async (transport, cancellationToken) => {
            for(var index = 0; index < 4; index++) {
                await transport.SendAsync(
                    new TransportContractMessage($"partial-{index}", index),
                    new TransportMessageOptions {
                        MessageId = $"partial-{index}",
                        PartitionKey = "batch-partial",
                    },
                    cancellationToken).ConfigureAwait(false);
            }

            await WaitForAsync(
                () => Count(probe.Received, "partial-2") >= 2 && probe.Received.Count >= 5,
                "partial batch retry").ConfigureAwait(false);

            // Give a transport that replays too much a chance to expose the duplicate.
            await Task.Delay(500, cancellationToken).ConfigureAwait(false);
        }).ConfigureAwait(false);

        MSTestAssertions.That(() => Count(probe.Received, "partial-0").Should().Be(1));
        MSTestAssertions.That(() => Count(probe.Received, "partial-1").Should().Be(1));
        MSTestAssertions.That(() => Count(probe.Received, "partial-2").Should().BeGreaterThanOrEqualTo(2));
        MSTestAssertions.That(() => Count(probe.Received, "partial-3").Should().BeGreaterThanOrEqualTo(1));
    }

    /// <summary>Stopping the transport cancels the batch handler's token.</summary>
    [TestMethod]
    public async Task Stop_CancelsTheInFlightBatchHandlerAsync() {
        var handler = new BlockingBatchHandler();
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        var serializer = new JsonMessageSerializer(Options.Create(new JsonMessageSerializerOptions()));
        var transport = await CreateTransportAsync(serializer, new BatchTransportHandler(handler)).ConfigureAwait(false);
        await transport.StartAsync(timeout.Token).ConfigureAwait(false);

        try {
            await transport.SendAsync(
                new TransportContractMessage("blocked", 0),
                new TransportMessageOptions {
                    MessageId = "blocked",
                    PartitionKey = "batch-cancel",
                },
                timeout.Token).ConfigureAwait(false);

            await handler.Entered.WaitAsync(TimeSpan.FromSeconds(15), timeout.Token).ConfigureAwait(false);
        }
        finally {
            await transport.StopAsync(timeout.Token).ConfigureAwait(false);
        }

        try {
            MSTestAssertions.That(() => handler.Cancelled.Should().BeTrue());
        }
        finally {
            await DisposeTransportAsync(transport).ConfigureAwait(false);
        }
    }

    private async Task RunAsync(TransportBatchProbe probe, Func<IMessageTransport, CancellationToken, Task> body) =>
        await RunAsync(new BatchTransportHandler(probe), body).ConfigureAwait(false);

    private async Task RunAsync(IMessageTransportHandler handler, Func<IMessageTransport, CancellationToken, Task> body) {
        var serializer = new JsonMessageSerializer(Options.Create(new JsonMessageSerializerOptions()));
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        var transport = await CreateTransportAsync(serializer, handler).ConfigureAwait(false);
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

    private static int Count(IReadOnlyList<TransportEnvelope> envelopes, string messageId) =>
        envelopes.Count(envelope => string.Equals(envelope.MessageId, messageId, StringComparison.Ordinal));

    private static async Task WaitForAsync(Func<bool> condition, string what) {
        var deadline = Environment.TickCount64 + 30_000;

        while(!condition()) {
            if(Environment.TickCount64 > deadline) {
                break;
            }

            await Task.Delay(25).ConfigureAwait(false);
        }

        MSTestAssertions.That(() => condition().Should().BeTrue($"timed out waiting for: {what}"));
    }

    private sealed class BlockingBatchHandler : IMessageBatchTransportHandler {
        private readonly TaskCompletionSource _entered = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private volatile bool _cancelled;

        public BatchReceiveOptions BatchOptions { get; } = new() {
            MaxBatchSize = 1,
            BatchTimeout = TimeSpan.FromMilliseconds(50),
        };

        public Task Entered => _entered.Task;

        public bool Cancelled => _cancelled;

        public async Task<TransportBatchResult> HandleBatchAsync(TransportBatch batch, CancellationToken cancellationToken = default) {
            _entered.TrySetResult();

            try {
                await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken).ConfigureAwait(false);
            }
            catch(OperationCanceledException) {
                _cancelled = true;
                throw;
            }

            return TransportBatchResult.AllSucceeded(batch.Count);
        }
    }
}
