//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//
namespace Jeninnet.CQRS.Tests;

/// <summary>
/// End-to-end trace propagation through the in-memory transport: one producer activity, one
/// consumer activity, and the same W3C trace id with baggage restored.
/// </summary>
[TestClass]
[DoNotParallelize]
public sealed class TransportTracePropagationTests {
    [TestMethod]
    public async Task Publish_PropagatesProducerTraceAndBaggageToConsumerAsync() {
        // Arrange
        var stopped = new List<Activity>();
        using var listener = new ActivityListener {
            ShouldListenTo = source => string.Equals(source.Name, CqrsDiagnosticNames.SOURCE_NAME, StringComparison.Ordinal),
            Sample = static (ref _) => ActivitySamplingResult.AllData,
            ActivityStopped = activity => {
                lock(stopped) {
                    stopped.Add(activity);
                }
            },
        };
        ActivitySource.AddActivityListener(listener);

        var handler = new RecordingHandler();
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton<IMessageTransportHandler>(handler);
        services.AddCqrsDiagnostics();
        services.AddCqrsInMemoryTransport();
        await using var provider = services.BuildServiceProvider();
        var transport = provider.GetRequiredService<IMessageTransport>();
        await transport.StartAsync().ConfigureAwait(false);

        using var producer = CqrsDiagnostics.ActivitySource.StartActivity("Producer", ActivityKind.Producer)!;
        producer.SetBaggage("tenant", "acme");
        var traceId = producer.TraceId;
        var spanId = producer.SpanId;

        // Act
        await transport.PublishAsync(new TraceMessage("hello")).ConfigureAwait(false);

        // Assert: the consumer is a remote child with the producer trace and baggage.
        var snapshot = handler.Single();
        MSTestAssertions.That(() => snapshot.TraceId.Should().Be(traceId));
        MSTestAssertions.That(() => snapshot.ParentSpanId.Should().Be(spanId));
        MSTestAssertions.That(() => snapshot.Kind.Should().Be(ActivityKind.Consumer));
        MSTestAssertions.That(() => snapshot.OperationName.Should().Be(CqrsDiagnosticNames.CONSUME_ACTIVITY));
        MSTestAssertions.That(() => snapshot.Baggage.Should().Be("acme"));
        MSTestAssertions.That(() => snapshot.TraceParent.Should().NotBeNull());

        Activity consume;
        lock(stopped) {
            consume = stopped.Single(activity => activity.OperationName == CqrsDiagnosticNames.CONSUME_ACTIVITY);
        }

        MSTestAssertions.That(() => consume.TraceId.Should().Be(traceId));
        MSTestAssertions.That(() => consume.ParentSpanId.Should().Be(spanId));
        MSTestAssertions.That(() => consume.GetTagItem(CqrsDiagnosticNames.MESSAGE_TYPE_TAG)!.ToString()!.Should().Contain(typeof(TraceMessage).FullName!));
    }

    [TestMethod]
    public async Task Publish_WithoutDiagnostics_StillCarriesTheTraceHeadersAsync() {
        // Arrange: no AddCqrsDiagnostics, so no consumer span is started.
        var handler = new RecordingHandler();
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton<IMessageTransportHandler>(handler);
        services.AddCqrsInMemoryTransport();
        await using var provider = services.BuildServiceProvider();
        var transport = provider.GetRequiredService<IMessageTransport>();
        await transport.StartAsync().ConfigureAwait(false);
        var producer = new Activity("producer").SetIdFormat(ActivityIdFormat.W3C).Start();

        try {
            // Act
            await transport.PublishAsync(new TraceMessage("headers-only")).ConfigureAwait(false);
        }
        finally {
            producer.Stop();
        }

        // Assert: the envelope still carries the producer's headers even without a listener.
        var snapshot = handler.Single();
        MSTestAssertions.That(() => snapshot.TraceParent.Should().Be(producer.Id));
        MSTestAssertions.That(() => snapshot.TraceId.Should().Be(producer.TraceId));
    }

    private sealed record TraceMessage(string Value);

    private sealed record Snapshot(
        string? TraceParent,
        ActivityTraceId TraceId,
        ActivitySpanId ParentSpanId,
        ActivityKind Kind,
        string OperationName,
        string? Baggage);

    private sealed class RecordingHandler : IMessageTransportHandler {
        private readonly List<Snapshot> _snapshots = [];

        public Task HandleAsync(TransportEnvelope envelope, CancellationToken cancellationToken = default) {
            var current = Activity.Current;

            _snapshots.Add(new Snapshot(
                envelope.Headers.TryGetValue(TransportHeaders.TraceParent, out var traceParent) ? traceParent : null,
                current?.TraceId ?? default,
                current?.ParentSpanId ?? default,
                current?.Kind ?? ActivityKind.Internal,
                current?.OperationName ?? string.Empty,
                current?.GetBaggageItem("tenant")));

            return Task.CompletedTask;
        }

        internal Snapshot Single() {
            lock(_snapshots) {
                return _snapshots.Single();
            }
        }
    }
}
