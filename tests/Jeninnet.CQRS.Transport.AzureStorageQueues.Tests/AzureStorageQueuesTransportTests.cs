//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//
namespace Jeninnet.CQRS.Transport.AzureStorageQueues.Tests;

/// <summary>
/// Azure Storage Queues adapter tests: the shared transport contract, dequeue-count poison
/// handling, restart redelivery, and the documented payload-size limit. The suite uses
/// CQRS_AZURITE_CONNECTION or the Azurite development storage shortcut.
/// </summary>
[TestClass]
public sealed class AzureStorageQueuesTransportTests : TransportContractTests {
    /// <inheritdoc />
    protected override bool RedeliversFailedHandlers => true;

    private static string? _connectionString;
    private static string? _providerError;
    private static bool _providerAvailable;

    [ClassInitialize]
    public static async Task ClassInitializeAsync(TestContext testContext) {
        _connectionString = Environment.GetEnvironmentVariable("CQRS_AZURITE_CONNECTION")
            ?? "UseDevelopmentStorage=true";

        try {
            var probeQueue = $"cqrs-test-probe-{Guid.NewGuid():N}";
            var client = new QueueClient(
                _connectionString,
                probeQueue,
                new QueueClientOptions(QueueClientOptions.ServiceVersion.V2023_11_03));
            await client.CreateIfNotExistsAsync(cancellationToken: testContext.CancellationToken).ConfigureAwait(false);
            await client.DeleteIfExistsAsync(cancellationToken: testContext.CancellationToken).ConfigureAwait(false);
            _providerAvailable = true;
        }
        catch(Exception exception) {
            _providerError = exception.Message;
            // The suite reports inconclusive per test when the emulator is unavailable.
        }
    }

    /// <inheritdoc />
    protected override Task<IMessageTransport> CreateTransportAsync(IMessageSerializer serializer, params IMessageTransportHandler[] handlers) {
        RequireProvider();

        var options = CreateOptions(UniquePrefix(), maxDeliveryCount: 3);

        return Task.FromResult<IMessageTransport>(new AzureStorageQueuesTransport(
            Options.Create(options),
            serializer,
            handlers,
            new TransportNamingConvention(options.QueuePrefix!),
            CreateDeadLetters()));
    }

    [TestMethod]
    public async Task PoisonMessage_IsDeadLetteredAfterTheDequeueLimitAsync() {
        RequireProvider();
        var deadLetters = CreateDeadLetters();
        var failed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var options = CreateOptions(UniquePrefix(), maxDeliveryCount: 1);
        var transport = new AzureStorageQueuesTransport(
            Options.Create(options),
            CreateSerializer(),
            [new FailingHandler(failed)],
            new TransportNamingConvention(options.QueuePrefix!),
            deadLetters);
        await transport.StartAsync(TestContext!.CancellationToken).ConfigureAwait(false);

        try {
            await transport.PublishAsync(new TransportContractMessage("poison", 1), cancellationToken: TestContext.CancellationToken).ConfigureAwait(false);
            await failed.Task.WaitAsync(TimeSpan.FromSeconds(20), TestContext.CancellationToken).ConfigureAwait(false);

            var entries = await WaitForDeadLetterAsync(deadLetters, TestContext.CancellationToken).ConfigureAwait(false);

            MSTestAssertions.That(() => entries.Should().HaveCount(1));
            MSTestAssertions.That(() => entries[0].CommandType.Should().Contain(nameof(TransportContractMessage)));
        }
        finally {
            await transport.StopAsync(CancellationToken.None).ConfigureAwait(false);
        }
    }

    [TestMethod]
    public async Task Restart_RedeliversAFailedMessageAsync() {
        RequireProvider();
        var prefix = UniquePrefix();
        var failed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var options = CreateOptions(prefix, maxDeliveryCount: 5);
        options.VisibilityTimeout = TimeSpan.FromSeconds(2);
        options.RetryDelay = TimeSpan.FromMilliseconds(200);
        var first = new AzureStorageQueuesTransport(
            Options.Create(options),
            CreateSerializer(),
            [new FailingHandler(failed)],
            new TransportNamingConvention(prefix),
            CreateDeadLetters());
        await first.StartAsync(TestContext!.CancellationToken).ConfigureAwait(false);

        try {
            await first.PublishAsync(new TransportContractMessage("retry", 2), cancellationToken: TestContext.CancellationToken).ConfigureAwait(false);
            await failed.Task.WaitAsync(TimeSpan.FromSeconds(20), TestContext.CancellationToken).ConfigureAwait(false);
        }
        finally {
            await first.StopAsync(CancellationToken.None).ConfigureAwait(false);
        }

        var probe = new TransportProbe();
        var second = new AzureStorageQueuesTransport(
            Options.Create(options),
            CreateSerializer(),
            [probe],
            new TransportNamingConvention(prefix),
            CreateDeadLetters());
        await second.StartAsync(TestContext.CancellationToken).ConfigureAwait(false);

        try {
            await SpinUntilAsync(() => probe.Received.Count >= 1, "redelivery after restart", TestContext.CancellationToken).ConfigureAwait(false);
            var body = (TransportContractMessage?)CreateSerializer().Deserialize(probe.Received[0].Payload.Span, typeof(TransportContractMessage));

            MSTestAssertions.That(() => body.Should().Be(new TransportContractMessage("retry", 2)));
        }
        finally {
            await second.StopAsync(CancellationToken.None).ConfigureAwait(false);
        }
    }

    [TestMethod]
    public async Task OversizePayload_IsRejectedBeforeSendingAsync() {
        RequireProvider();
        var options = CreateOptions(UniquePrefix(), maxDeliveryCount: 3);
        options.MaxMessageBytes = 256;
        var transport = new AzureStorageQueuesTransport(
            Options.Create(options),
            CreateSerializer(),
            [new TransportProbe()],
            new TransportNamingConvention(options.QueuePrefix!),
            CreateDeadLetters());
        await transport.StartAsync(TestContext!.CancellationToken).ConfigureAwait(false);

        try {
            var thrown = await CaptureAsync(() => transport.SendAsync(
                new TransportContractMessage(new string('x', 1_000), 1),
                cancellationToken: TestContext.CancellationToken)).ConfigureAwait(false);

            MSTestAssertions.That(() => thrown.Should().BeOfType<ArgumentException>());
            MSTestAssertions.That(() => thrown!.Message.Should().Contain("configured maximum"));
        }
        finally {
            await transport.StopAsync(CancellationToken.None).ConfigureAwait(false);
        }
    }

    private static AzureStorageQueuesTransportOptions CreateOptions(string prefix, int maxDeliveryCount) =>
        new() {
            ConnectionString = _connectionString!,
            QueuePrefix = prefix,
            EnsureQueues = true,
            PollInterval = TimeSpan.FromMilliseconds(50),
            VisibilityTimeout = TimeSpan.FromSeconds(2),
            RetryDelay = TimeSpan.FromMilliseconds(200),
            MaxDeliveryCount = maxDeliveryCount,
            MaxMessageBytes = 48 * 1024,
        };

    private static JsonMessageSerializer CreateSerializer() =>
        new(Options.Create(new JsonMessageSerializerOptions()));

    private static InMemoryDeadLetterStore CreateDeadLetters() =>
        new(Options.Create(new DeadLetterOptions()));

    private static string UniquePrefix() =>
        $"azqtest-{Guid.NewGuid():N}";

    private static async Task<IReadOnlyList<DeadLetterEntry>> WaitForDeadLetterAsync(InMemoryDeadLetterStore store, CancellationToken cancellationToken) {
        var deadline = Environment.TickCount64 + 20_000;

        while(Environment.TickCount64 < deadline) {
            var entries = await store.ListAsync(cancellationToken).ConfigureAwait(false);

            if(entries.Count > 0) {
                return entries;
            }

            await Task.Delay(50, cancellationToken).ConfigureAwait(false);
        }

        return await store.ListAsync(cancellationToken).ConfigureAwait(false);
    }

    private static async Task SpinUntilAsync(Func<bool> condition, string what, CancellationToken cancellationToken) {
        var deadline = Environment.TickCount64 + 20_000;

        while(!condition() && Environment.TickCount64 < deadline) {
            await Task.Delay(50, cancellationToken).ConfigureAwait(false);
        }

        MSTestAssertions.That(() => condition().Should().BeTrue($"timed out waiting for: {what}"));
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

    private static void RequireProvider() {
        if(!_providerAvailable) {
            MSTestAssertions.That(() => throw new AssertInconclusiveException($"Azure Storage Queues is not available; start Azurite or set CQRS_AZURITE_CONNECTION. {_providerError}"));
        }
    }

    private sealed class FailingHandler(TaskCompletionSource firstFailure) : IMessageTransportHandler {
        public Task HandleAsync(TransportEnvelope envelope, CancellationToken cancellationToken = default) {
            firstFailure.TrySetResult();

            throw new InvalidOperationException("benchmark failure");
        }
    }
}
