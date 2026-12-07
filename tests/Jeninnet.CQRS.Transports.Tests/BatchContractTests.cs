//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//
namespace Jeninnet.CQRS.Transports.Tests;

/// <summary>
/// The batch contract's own invariants: bounds validation, contiguous per-message results, and
/// the single-handler adapter.
/// </summary>
[TestClass]
public sealed class BatchContractTests {
    [TestMethod]
    public void BatchReceiveOptions_RejectValuesOutsideTheBounds() {
        var size = Capture<EndpointConfigurationException>(
            () => new BatchReceiveOptions { MaxBatchSize = 0 }.Validate("orders"));
        var timeout = Capture<EndpointConfigurationException>(
            () => new BatchReceiveOptions { BatchTimeout = TimeSpan.Zero }.Validate("orders"));

        MSTestAssertions.That(() => size.Message.Should().Contain("max batch size"));
        MSTestAssertions.That(() => timeout.Message.Should().Contain("batch timeout"));
    }

    [TestMethod]
    public void TransportBatch_RejectsAnEmptySet() {
        var thrown = Capture<ArgumentException>(() => _ = new TransportBatch([]));

        MSTestAssertions.That(() => thrown.ParamName.Should().Be("envelopes"));
    }

    [TestMethod]
    public void TransportBatchResult_RequiresContiguousUniqueIndexes() {
        var gap = Capture<ArgumentException>(() => TransportBatchResult.Create([
            TransportBatchItemResult.Success(0),
            TransportBatchItemResult.Success(2),
        ]));
        var duplicate = Capture<ArgumentException>(() => TransportBatchResult.Create([
            TransportBatchItemResult.Success(0),
            TransportBatchItemResult.Success(0),
        ]));

        MSTestAssertions.That(() => gap.Message.Should().Contain("contiguous"));
        MSTestAssertions.That(() => duplicate.Message.Should().Contain("contiguous"));
    }

    [TestMethod]
    public async Task Adapter_RejectsAResultCountThatDoesNotMatchTheBatchAsync() {
        var adapter = new BatchTransportHandler(new WrongCountBatchHandler());
        var batch = new TransportBatch([
            CreateEnvelope("message-1"),
            CreateEnvelope("message-2"),
        ]);

        var thrown = await CaptureAsync(() => adapter.HandleBatchAsync(batch)).ConfigureAwait(false);

        MSTestAssertions.That(() => thrown.Should().BeOfType<InvalidOperationException>());
        MSTestAssertions.That(() => thrown!.Message.Should().Contain("1 results for 2 envelopes"));
    }

    [TestMethod]
    public async Task SingleHandlerAdapter_ReturnsPerItemResultsAsync() {
        var handler = new SelectiveHandler("message-2");
        var adapter = new BatchTransportHandler(handler, new BatchReceiveOptions());
        var batch = new TransportBatch([
            CreateEnvelope("message-1"),
            CreateEnvelope("message-2"),
            CreateEnvelope("message-3"),
        ]);

        var result = await adapter.HandleBatchAsync(batch).ConfigureAwait(false);

        MSTestAssertions.That(() => result.Items.Select(static item => item.Succeeded).Should().Equal(true, false, true));
        MSTestAssertions.That(() => result.FirstFailedIndex.Should().Be(1));
        MSTestAssertions.That(() => result.Items[1].Error.Should().BeOfType<InvalidOperationException>());
    }

    [TestMethod]
    public async Task SingleHandlerAdapter_ThrowsWhenTheOnlyItemFailsAsync() {
        var adapter = new BatchTransportHandler(new SelectiveHandler("message-1"), new BatchReceiveOptions());

        var thrown = await CaptureAsync(() => adapter.HandleAsync(CreateEnvelope("message-1"))).ConfigureAwait(false);

        MSTestAssertions.That(() => thrown.Should().BeOfType<InvalidOperationException>());
        MSTestAssertions.That(() => thrown!.Message.Should().Be("rejected message-1"));
    }

    private static TransportEnvelope CreateEnvelope(string messageId) =>
        new(
            messageId,
            typeof(TransportContractMessage).FullName ?? nameof(TransportContractMessage),
            "application/json",
            Array.Empty<byte>(),
            CorrelationId: null,
            CausationId: null,
            TenantId: null,
            PartitionKey: null,
            DateTimeOffset.UtcNow,
            new Dictionary<string, string>(StringComparer.Ordinal),
            new TransportTopology("exchange", "queue", "topic", "routing-key"),
            TransportDeliveryMode.Send);

    private static TException Capture<TException>(Action action) where TException : Exception {
        try {
            action();
        }
        catch(TException exception) {
            return exception;
        }

        throw new InvalidOperationException($"Expected {typeof(TException).Name}.");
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

    private sealed class SelectiveHandler(string rejectedMessageId) : IMessageTransportHandler {
        public Task HandleAsync(TransportEnvelope envelope, CancellationToken cancellationToken = default) {
            if(string.Equals(envelope.MessageId, rejectedMessageId, StringComparison.Ordinal)) {
                throw new InvalidOperationException($"rejected {envelope.MessageId}");
            }

            return Task.CompletedTask;
        }
    }

    private sealed class WrongCountBatchHandler : IMessageBatchTransportHandler {
        public BatchReceiveOptions BatchOptions { get; } = new();

        public Task<TransportBatchResult> HandleBatchAsync(TransportBatch batch, CancellationToken cancellationToken = default) =>
            Task.FromResult(TransportBatchResult.AllSucceeded(batch.Count - 1));
    }
}
