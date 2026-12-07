//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//
using System.Globalization;

namespace Jeninnet.CQRS.Tests;

/// <summary>Deterministic fault injection, inbox dedupe, and outbox retry/dead-letter behavior.</summary>
[TestClass]
public sealed class FaultInjectionTransportTests {
    public TestContext? TestContext { get; set; }

    [TestMethod]
    public async Task Duplicate_Delivery_IsSuppressedByTheInboxAsync() {
        var serializer = new JsonMessageSerializer(Options.Create(new JsonMessageSerializerOptions()));
        var inbox = new InMemoryInboxStore();
        var effects = new List<string>();
        var inner = new InMemoryTransport(
            serializer,
            [new InboxHandler(inbox, effects)],
            new TransportNamingConvention("fault"));
        var transport = new FaultInjectingTransport(
            inner,
            new FaultInjectionPlan(FaultInjectionAction.Duplicate));

        await transport.StartAsync().ConfigureAwait(false);
        await transport.PublishAsync(
            new TestMessage("duplicate"),
            typeof(TestMessage),
            new TransportMessageOptions { MessageId = "dup-1" },
            TestContext!.CancellationToken).ConfigureAwait(false);

        MSTestAssertions.That(() => transport.Delivered.Should().Be(2));
        MSTestAssertions.That(() => transport.Duplicated.Should().Be(1));
        MSTestAssertions.That(() => effects.Should().Equal(["dup-1"]));
        var processed = await inbox.IsProcessedAsync("dup-1", cancellationToken: TestContext.CancellationToken).ConfigureAwait(false);
        MSTestAssertions.That(() => processed.Should().BeTrue());
    }

    [TestMethod]
    public async Task FailAck_RetriesAndDeadLettersAtThePoisonThresholdAsync() {
        var clock = new TestTimeProvider(DateTimeOffset.Parse("2026-12-07T00:00:00Z", CultureInfo.InvariantCulture));
        var outbox = new InMemoryOutboxStore(clock);
        var deadLetters = new InMemoryDeadLetterStore(Options.Create(new DeadLetterOptions()));
        var inner = new RecordingTransport();
        using var metrics = new OutboxRelayMetrics(outbox, clock);
        using var worker = new OutboxRelayWorker<FaultInjectingTransport>(
            outbox,
            new FaultInjectingTransport(inner, new FaultInjectionPlan(FaultInjectionAction.FailAck)),
            deadLetters,
            Options.Create(new OutboxRelayOptions {
                MaxAttempts = 1,
                BatchSize = 1,
                LeaseDuration = TimeSpan.FromMinutes(1),
                OwnerId = "fault-test",
            }),
            clock,
            metrics);

        await outbox.StageAsync(
            new DeferredEnvelope<TestMessage>(new TestMessage("poison"), clock.GetUtcNow(), null),
            TestContext!.CancellationToken).ConfigureAwait(false);
        var result = await worker.RelayOnceAsync(TestContext.CancellationToken).ConfigureAwait(false);
        var entries = await deadLetters.ListAsync(TestContext.CancellationToken).ConfigureAwait(false);

        MSTestAssertions.That(() => result.DeadLettered.Should().Be(1));
        MSTestAssertions.That(() => result.Published.Should().Be(0));
        MSTestAssertions.That(() => entries.Should().HaveCount(1));
        MSTestAssertions.That(() => entries[0].LastErrorType.Should().Contain(nameof(TransportFaultException)));
    }

    [TestMethod]
    public async Task FailAck_RetriesThenSucceedsAsync() {
        var clock = new TestTimeProvider(DateTimeOffset.Parse("2026-12-07T00:00:00Z", CultureInfo.InvariantCulture));
        var outbox = new InMemoryOutboxStore(clock);
        var deadLetters = new InMemoryDeadLetterStore(Options.Create(new DeadLetterOptions()));
        var inner = new RecordingTransport();
        using var metrics = new OutboxRelayMetrics(outbox, clock);
        using var worker = new OutboxRelayWorker<FaultInjectingTransport>(
            outbox,
            new FaultInjectingTransport(
                inner,
                new FaultInjectionPlan(FaultInjectionAction.FailAck, FaultInjectionAction.Pass)),
            deadLetters,
            Options.Create(new OutboxRelayOptions {
                MaxAttempts = 2,
                BatchSize = 1,
                InitialRetryDelay = TimeSpan.FromSeconds(1),
                LeaseDuration = TimeSpan.FromMinutes(1),
                OwnerId = "fault-test",
            }),
            clock,
            metrics);

        await outbox.StageAsync(
            new DeferredEnvelope<TestMessage>(new TestMessage("retry"), clock.GetUtcNow(), null),
            TestContext!.CancellationToken).ConfigureAwait(false);
        var first = await worker.RelayOnceAsync(TestContext.CancellationToken).ConfigureAwait(false);
        clock.Advance(TimeSpan.FromSeconds(1));
        var second = await worker.RelayOnceAsync(TestContext.CancellationToken).ConfigureAwait(false);
        var pending = await outbox.ListAsync(TestContext.CancellationToken).ConfigureAwait(false);
        var entries = await deadLetters.ListAsync(TestContext.CancellationToken).ConfigureAwait(false);

        MSTestAssertions.That(() => first.Retried.Should().Be(1));
        MSTestAssertions.That(() => second.Published.Should().Be(1));
        MSTestAssertions.That(() => pending.Should().BeEmpty());
        MSTestAssertions.That(() => entries.Should().BeEmpty());
        // FailAck simulates a broker nack after delivery, so at-least-once retry delivers twice.
        MSTestAssertions.That(() => inner.Messages.Should().Equal(["retry", "retry"]));
    }

    [TestMethod]
    public async Task Reorder_ReleasesTheWindowInReverseOrderAsync() {
        var inner = new RecordingTransport();
        var plan = new FaultInjectionPlan(
            FaultInjectionAction.Reorder,
            FaultInjectionAction.Reorder,
            FaultInjectionAction.Reorder) {
            ReorderWindow = 3,
        };
        var transport = new FaultInjectingTransport(inner, plan);

        await transport.PublishAsync(new TestMessage("1"), typeof(TestMessage), cancellationToken: TestContext!.CancellationToken).ConfigureAwait(false);
        await transport.PublishAsync(new TestMessage("2"), typeof(TestMessage), cancellationToken: TestContext.CancellationToken).ConfigureAwait(false);
        await transport.PublishAsync(new TestMessage("3"), typeof(TestMessage), cancellationToken: TestContext.CancellationToken).ConfigureAwait(false);

        MSTestAssertions.That(() => inner.Messages.Should().Equal(["3", "2", "1"]));
        MSTestAssertions.That(() => transport.Delivered.Should().Be(3));
    }

    [TestMethod]
    public async Task Delay_UsesTheConfiguredHook_AndDeliversOnceAsync() {
        var inner = new RecordingTransport();
        var plan = new FaultInjectionPlan(FaultInjectionAction.Delay) {
            Delay = TimeSpan.FromMilliseconds(25),
        };
        var requested = TimeSpan.Zero;
        var transport = new FaultInjectingTransport(inner, plan, (delay, _) => {
            requested = delay;

            return Task.CompletedTask;
        });

        await transport.SendAsync(new TestMessage("delayed"), typeof(TestMessage), cancellationToken: TestContext!.CancellationToken).ConfigureAwait(false);

        MSTestAssertions.That(() => requested.Should().Be(plan.Delay));
        MSTestAssertions.That(() => inner.Messages.Should().Equal(["delayed"]));
    }

    [TestMethod]
    public async Task ExhaustedPlan_PassesThroughAsync() {
        var inner = new RecordingTransport();
        var transport = new FaultInjectingTransport(inner, new FaultInjectionPlan(FaultInjectionAction.Drop));

        await transport.SendAsync(new TestMessage("dropped"), typeof(TestMessage), cancellationToken: TestContext!.CancellationToken).ConfigureAwait(false);
        await transport.SendAsync(new TestMessage("passed"), typeof(TestMessage), cancellationToken: TestContext.CancellationToken).ConfigureAwait(false);

        MSTestAssertions.That(() => transport.Dropped.Should().Be(1));
        MSTestAssertions.That(() => inner.Messages.Should().Equal(["passed"]));
    }

    [TestMethod]
    public void InvalidPlan_IsRejected() {
        var unknown = Capture<ArgumentOutOfRangeException>(
            () => _ = new FaultInjectionPlan((FaultInjectionAction)99));
        var invalidWindowPlan = new FaultInjectionPlan {
            ReorderWindow = 0,
        };
        var window = Capture<ArgumentOutOfRangeException>(
            () => _ = new FaultInjectingTransport(new RecordingTransport(), invalidWindowPlan));

        MSTestAssertions.That(() => unknown.ParamName.Should().Be("actions"));
        MSTestAssertions.That(() => window.ParamName.Should().Be("plan"));
    }

    private static TException Capture<TException>(Action action) where TException : Exception {
        TException? captured = null;

        try {
            action();
        }
        catch(TException exception) {
            captured = exception;
        }

        MSTestAssertions.That(() => captured.Should().NotBeNull());

        return captured!;
    }

    public sealed record TestMessage(string Value) : ICommand;

    private sealed class InboxHandler(InMemoryInboxStore inbox, List<string> effects) : IMessageTransportHandler {
        public async Task HandleAsync(TransportEnvelope envelope, CancellationToken cancellationToken = default) {
            var claimed = await inbox.TryBeginAsync(
                new InboxMessage(envelope.MessageId, DateTimeOffset.UtcNow),
                cancellationToken).ConfigureAwait(false);

            if(!claimed) {
                return;
            }

            effects.Add(envelope.MessageId);
            await inbox.CompleteAsync(
                envelope.MessageId,
                tenantId: null,
                resultHash: null,
                DateTimeOffset.UtcNow,
                cancellationToken).ConfigureAwait(false);
        }
    }

    private sealed class RecordingTransport : IMessageTransport {
        public List<string> Messages { get; } = [];

        public Task SendAsync(object message, Type messageType, TransportMessageOptions? options = null, CancellationToken cancellationToken = default) {
            Messages.Add(((TestMessage)message).Value);
            return Task.CompletedTask;
        }

        public Task PublishAsync(object message, Type messageType, TransportMessageOptions? options = null, CancellationToken cancellationToken = default) {
            Messages.Add(((TestMessage)message).Value);
            return Task.CompletedTask;
        }

        public Task StartAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;

        public Task StopAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
    }

    private sealed class TestTimeProvider(DateTimeOffset now) : TimeProvider {
        private DateTimeOffset _now = now;

        public override DateTimeOffset GetUtcNow() => _now;

        public void Advance(TimeSpan by) => _now += by;
    }
}
