//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//
namespace Jeninnet.CQRS.Tests;

/// <summary>
/// Characterization tests for CQRS-124: commands staged in a transaction are delivered only after
/// commit, relay rows honor send/publish and schema version, lease recovery can redeliver
/// (at-least-once), and poison commands are dead-lettered.
/// </summary>
[TestClass]
[DoNotParallelize]
public sealed class CommandOutboxTests {
    public TestContext? TestContext { get; set; }

    [TestMethod]
    public async Task CommittedTransaction_DeliversTheCommandAfterCommitAsync() {
        // Arrange
        var (broker, store, transport, log, _) = BuildTransactionHost();

        // Act
        await broker.DispatchAsync(new StageCommand("kept", Fail: false), TestContext!.CancellationToken).ConfigureAwait(false);

        // Assert: transaction begin -> handler -> commit -> transport send.
        MSTestAssertions.That(() => log.Should().Equal(["begin", "handle", "commit", "send:kept"]));
        MSTestAssertions.That(() => transport.Sent.Should().HaveCount(1));
        MSTestAssertions.That(() => transport.Sent[0].Options!.MessageVersion.Should().Be(2));
        MSTestAssertions.That(() => store.ListAsync(TestContext!.CancellationToken).GetAwaiter().GetResult().Should().BeEmpty());
    }

    [TestMethod]
    public async Task PostCommitDeliveryFailure_LeavesTheCommandForTheDispatcherAsync() {
        // Arrange: the commit succeeds, but the first transport send fails.
        var (broker, store, transport, log, provider) = BuildTransactionHost();
        transport.Fail = true;

        // Act: the command must not fail; the row stays for the dispatcher.
        await broker.DispatchAsync(new StageCommand("retry", Fail: false), TestContext!.CancellationToken).ConfigureAwait(false);

        // Assert
        MSTestAssertions.That(() => log.Should().Equal(["begin", "handle", "commit"]));
        MSTestAssertions.That(() => store.ListAsync(TestContext!.CancellationToken).GetAwaiter().GetResult().Should().HaveCount(1));

        transport.Fail = false;
        ((ManualClock)provider.GetRequiredService<TimeProvider>()).Advance(TimeSpan.FromSeconds(1));
        var dispatcher = provider.GetServices<IHostedService>().OfType<OutboxDispatcher>().Single();
        var delivered = await dispatcher.DispatchPendingAsync(TestContext!.CancellationToken).ConfigureAwait(false);

        MSTestAssertions.That(() => delivered.Should().Be(1));
        MSTestAssertions.That(() => log.Should().Equal(["begin", "handle", "commit", "send:retry"]));
        MSTestAssertions.That(() => store.ListAsync(TestContext!.CancellationToken).GetAwaiter().GetResult().Should().BeEmpty());
    }

    [TestMethod]
    public async Task RolledBackTransaction_DiscardsTheStagedCommandAsync() {
        // Arrange
        var (broker, store, transport, log, _) = BuildTransactionHost();

        // Act: the handler stages, then throws, so the transaction and outbox roll back.
        var thrown = await CaptureAsync(() => broker.DispatchAsync(
            new StageCommand("lost", Fail: true),
            TestContext!.CancellationToken)).ConfigureAwait(false);

        // Assert
        MSTestAssertions.That(() => thrown.Should().BeOfType<InvalidOperationException>());
        MSTestAssertions.That(() => log.Should().Equal(["begin", "handle", "rollback"]));
        MSTestAssertions.That(() => transport.Sent.Should().BeEmpty());
        MSTestAssertions.That(() => store.ListAsync(TestContext!.CancellationToken).GetAwaiter().GetResult().Should().BeEmpty());
    }

    [TestMethod]
    public async Task Relay_UsesSendOrPublish_AndPreservesTheMessageVersionAndKeyAsync() {
        // Arrange
        var log = new List<string>();
        var transport = new RecordingTransport(log);
        var services = new ServiceCollection();
        services.AddSingleton(log);
        services.AddSingleton<IMessageTransport>(transport);
        services.AddCqrsDeadLetters();
        services.AddCqrsOutboxRelay<RecordingTransport>();
        await using var provider = services.BuildServiceProvider();
        var outbox = provider.GetRequiredService<ICommandOutbox>();
        var worker = provider.GetServices<IHostedService>().OfType<OutboxRelayWorker<RecordingTransport>>().Single();

        // Act: one point-to-point send and one publish.
        await outbox.StageAsync(
            new SentCommand("send"),
            new OutboxCommandOptions { DeliveryMode = TransportDeliveryMode.Send, MessageVersion = 3 },
            TestContext!.CancellationToken).ConfigureAwait(false);
        await outbox.StageAsync(
            new SentCommand("publish"),
            new OutboxCommandOptions { DeliveryMode = TransportDeliveryMode.Publish },
            TestContext!.CancellationToken).ConfigureAwait(false);
        await worker.RelayOnceAsync(TestContext!.CancellationToken).ConfigureAwait(false);

        // Assert
        MSTestAssertions.That(() => transport.Sent.Should().HaveCount(1));
        MSTestAssertions.That(() => transport.Sent[0].Message.Should().Be(new SentCommand("send")));
        MSTestAssertions.That(() => transport.Sent[0].Options!.MessageVersion.Should().Be(3));
        MSTestAssertions.That(() => transport.Sent[0].Options!.MessageId.Should().NotBeNullOrWhiteSpace());
        MSTestAssertions.That(() => transport.Published.Should().HaveCount(1));
        MSTestAssertions.That(() => transport.Published[0].Message.Should().Be(new SentCommand("publish")));
        MSTestAssertions.That(() => provider.GetRequiredService<IOutboxStore>().ListAsync(TestContext!.CancellationToken)
            .GetAwaiter().GetResult().Should().BeEmpty());
    }

    [TestMethod]
    public async Task LeaseRecovery_CanRedeliverTheSameCommandAsync() {
        // Arrange: the first publish succeeds but the completion is lost, so the lease expires.
        var log = new List<string>();
        var transport = new RecordingTransport(log);
        var store = new FlakyCompleteStore(new InMemoryOutboxStore());
        var clock = new ManualClock();
        var services = new ServiceCollection();
        services.AddSingleton(log);
        services.AddSingleton<IMessageTransport>(transport);
        services.AddSingleton<IOutboxStore>(store);
        services.AddSingleton<TimeProvider>(clock);
        services.AddCqrsDeadLetters();
        services.AddCqrsOutboxRelay<RecordingTransport>(options => {
            options.LeaseDuration = TimeSpan.FromSeconds(30);
            options.MaxAttempts = 5;
        });
        await using var provider = services.BuildServiceProvider();
        var outbox = provider.GetRequiredService<ICommandOutbox>();
        var worker = provider.GetServices<IHostedService>().OfType<OutboxRelayWorker<RecordingTransport>>().Single();

        // Act
        await outbox.StageAsync(new SentCommand("duplicate"), cancellationToken: TestContext!.CancellationToken).ConfigureAwait(false);
        var first = await worker.RelayOnceAsync(TestContext!.CancellationToken).ConfigureAwait(false);
        clock.Advance(TimeSpan.FromMinutes(1));
        var second = await worker.RelayOnceAsync(TestContext!.CancellationToken).ConfigureAwait(false);

        // Assert: completion was lost once, so the same row is delivered twice (at-least-once).
        MSTestAssertions.That(() => first.Published.Should().Be(1));
        MSTestAssertions.That(() => second.Published.Should().Be(1));
        MSTestAssertions.That(() => transport.Sent.Should().HaveCount(2));
        MSTestAssertions.That(() => transport.Sent[0].Options!.MessageId.Should().Be(transport.Sent[1].Options!.MessageId));
        MSTestAssertions.That(() => store.ListAsync(TestContext!.CancellationToken).GetAwaiter().GetResult().Should().BeEmpty());
    }

    [TestMethod]
    public async Task PoisonCommand_IsDeadLetteredWithDiagnosticsAsync() {
        // Arrange
        var log = new List<string>();
        var transport = new RecordingTransport(log) { Fail = true };
        var clock = new ManualClock();
        var services = new ServiceCollection();
        services.AddSingleton(log);
        services.AddSingleton<IMessageTransport>(transport);
        services.AddSingleton<TimeProvider>(clock);
        services.AddCqrsDeadLetters();
        services.AddCqrsOutboxRelay<RecordingTransport>(options => {
            options.MaxAttempts = 2;
            options.InitialRetryDelay = TimeSpan.FromSeconds(1);
            options.MaxRetryDelay = TimeSpan.FromSeconds(1);
        });
        await using var provider = services.BuildServiceProvider();
        var outbox = provider.GetRequiredService<ICommandOutbox>();
        var worker = provider.GetServices<IHostedService>().OfType<OutboxRelayWorker<RecordingTransport>>().Single();

        // Act
        await outbox.StageAsync(new SentCommand("poison"), cancellationToken: TestContext!.CancellationToken).ConfigureAwait(false);
        var first = await worker.RelayOnceAsync(TestContext!.CancellationToken).ConfigureAwait(false);
        clock.Advance(TimeSpan.FromSeconds(1));
        var second = await worker.RelayOnceAsync(TestContext!.CancellationToken).ConfigureAwait(false);
        var deadLetters = await provider.GetRequiredService<IDeadLetterStore>()
            .ListAsync(TestContext!.CancellationToken).ConfigureAwait(false);

        // Assert
        MSTestAssertions.That(() => first.Retried.Should().Be(1));
        MSTestAssertions.That(() => second.DeadLettered.Should().Be(1));
        MSTestAssertions.That(() => deadLetters.Should().HaveCount(1));
        MSTestAssertions.That(() => deadLetters[0].CommandType.Should().Contain(nameof(SentCommand)));
        MSTestAssertions.That(() => deadLetters[0].LastErrorMessage.Should().Be("transport down"));
    }

    private static (ICqrsBroker Broker, IOutboxStore Store, RecordingTransport Transport, List<string> Log, IServiceProvider Provider) BuildTransactionHost() {
        var log = new List<string>();
        var transport = new RecordingTransport(log);
        var services = new ServiceCollection();
        services.AddSingleton(log);
        services.AddSingleton<TimeProvider>(new ManualClock());
        services.AddSingleton<IMessageTransport>(transport);
        services.AddTransient<ICommandDispatcher, CommandDispatcher>();
        services.AddTransient<IQueryDispatcher, QueryDispatcher>();
        services.AddTransient<ICqrsBroker, CqrsBroker>();
        services.AddTransient<ICommandHandler<StageCommand>, StageCommandHandler>();
        services.AddCqrsTransactionBehavior();
        services.AddTransient<ITransactionScope, RecordingTransactionScope>();
        services.AddCqrsNotificationOutbox();
        var provider = services.BuildServiceProvider();

        return (
            provider.GetRequiredService<ICqrsBroker>(),
            provider.GetRequiredService<IOutboxStore>(),
            transport,
            log,
            provider);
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

    private sealed record StageCommand(string Name, bool Fail) : ICommand;

    private sealed record SentCommand(string Name) : ICommand;

    private sealed class StageCommandHandler(ICommandOutbox outbox, List<string> log) : ICommandHandler<StageCommand> {
        public async Task<Unit> HandleAsync(StageCommand command, CancellationToken cancellationToken) {
            log.Add("handle");
            await outbox.StageAsync(
                new SentCommand(command.Name),
                new OutboxCommandOptions { DeliveryMode = TransportDeliveryMode.Send, MessageVersion = 2 },
                cancellationToken).ConfigureAwait(false);

            if(command.Fail) {
                throw new InvalidOperationException("handler failed");
            }

            return Unit.Value;
        }
    }

    private sealed class RecordingTransactionScope(List<string> log) : ITransactionScope {
        public Task BeginAsync(CancellationToken cancellationToken) {
            log.Add("begin");

            return Task.CompletedTask;
        }

        public Task CommitAsync(CancellationToken cancellationToken) {
            log.Add("commit");

            return Task.CompletedTask;
        }

        public Task RollbackAsync(CancellationToken cancellationToken) {
            log.Add("rollback");

            return Task.CompletedTask;
        }
    }

    private sealed record PublishedMessage(object Message, Type MessageType, TransportMessageOptions? Options);

    private sealed class RecordingTransport(List<string> log) : IMessageTransport {
        private readonly Lock _sync = new();
        private readonly List<PublishedMessage> _sent = [];
        private readonly List<PublishedMessage> _published = [];

        internal bool Fail { get; set; }

        internal IReadOnlyList<PublishedMessage> Sent {
            get {
                lock(_sync) {
                    return [.. _sent];
                }
            }
        }

        internal IReadOnlyList<PublishedMessage> Published {
            get {
                lock(_sync) {
                    return [.. _published];
                }
            }
        }

        public Task SendAsync(object message, Type messageType, TransportMessageOptions? options = null, CancellationToken cancellationToken = default) {
            Record(message, messageType, options, _sent, "send");

            return Task.CompletedTask;
        }

        public Task PublishAsync(object message, Type messageType, TransportMessageOptions? options = null, CancellationToken cancellationToken = default) {
            Record(message, messageType, options, _published, "publish");

            return Task.CompletedTask;
        }

        public Task StartAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;

        public Task StopAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;

        private void Record(object message, Type messageType, TransportMessageOptions? options, List<PublishedMessage> target, string verb) {
            if(Fail) {
                throw new InvalidOperationException("transport down");
            }

            lock(_sync) {
                log.Add($"{verb}:{((SentCommand)message).Name}");
                target.Add(new PublishedMessage(message, messageType, options));
            }
        }
    }

    private sealed class FlakyCompleteStore(IOutboxStore inner) : IOutboxStore {
        private bool _failNextCompletion = true;

        public Task<string> StageAsync(IDeferredEnvelope notification, CancellationToken cancellationToken = default) =>
            inner.StageAsync(notification, cancellationToken);

        public Task<IReadOnlyList<(string Key, IDeferredEnvelope Notification)>> ListAsync(CancellationToken cancellationToken = default) =>
            inner.ListAsync(cancellationToken);

        public Task CompleteAsync(string key, CancellationToken cancellationToken = default) =>
            inner.CompleteAsync(key, cancellationToken);

        public Task<IReadOnlyList<OutboxLease>> LeaseAsync(
            string owner,
            int batchSize,
            TimeSpan leaseDuration,
            DateTimeOffset now,
            CancellationToken cancellationToken = default) =>
            inner.LeaseAsync(owner, batchSize, leaseDuration, now, cancellationToken);

        public Task<bool> CompleteLeaseAsync(string key, string owner, DateTimeOffset now, CancellationToken cancellationToken = default) {
            if(_failNextCompletion) {
                _failNextCompletion = false;

                return Task.FromResult(false);
            }

            return inner.CompleteLeaseAsync(key, owner, now, cancellationToken);
        }

        public Task<bool> FailLeaseAsync(
            string key,
            string owner,
            Exception error,
            int attempts,
            DateTimeOffset nextAttemptUtc,
            DateTimeOffset now,
            CancellationToken cancellationToken = default) =>
            inner.FailLeaseAsync(key, owner, error, attempts, nextAttemptUtc, now, cancellationToken);

        public Task<bool> ReleaseLeaseAsync(string key, string owner, DateTimeOffset now, CancellationToken cancellationToken = default) =>
            inner.ReleaseLeaseAsync(key, owner, now, cancellationToken);
    }

    private sealed class ManualClock : TimeProvider {
        private DateTimeOffset _utcNow = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);

        public override DateTimeOffset GetUtcNow() => _utcNow;

        internal void Advance(TimeSpan amount) => _utcNow += amount;
    }
}
