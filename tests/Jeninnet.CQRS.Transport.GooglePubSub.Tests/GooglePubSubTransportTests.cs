//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//
namespace Jeninnet.CQRS.Transport.GooglePubSub.Tests;

/// <summary>
/// Google Cloud Pub/Sub adapter tests: the shared transport contract plus redelivery and the
/// native dead-letter topic. The suite uses the Pub/Sub emulator through Testcontainers, or an
/// external endpoint supplied through <c>PUBSUB_EMULATOR_HOST</c>. Unit tests run without a broker.
/// </summary>
[TestClass]
public sealed class GooglePubSubTransportTests : TransportContractTests {
    /// <inheritdoc />
    protected override bool RedeliversFailedHandlers => true;

    private const string ProjectId = "jeninnet-cqrs-tests";
    private const int EmulatorPort = 8085;
    private static IContainer? _container;
    private static string? _host;
    private static bool _brokerAvailable;
    private static int _transportCounter;

    [ClassInitialize]
    public static async Task ClassInitializeAsync(TestContext testContext) {
        var externalHost = Environment.GetEnvironmentVariable("PUBSUB_EMULATOR_HOST")
            ?? Environment.GetEnvironmentVariable("JENINNET_PUBSUB_EMULATOR_HOST");

        if(!string.IsNullOrWhiteSpace(externalHost)) {
            _host = externalHost;
            _brokerAvailable = true;

            return;
        }

        if(!await DockerAvailability.IsAvailableAsync(testContext.CancellationToken).ConfigureAwait(false)) {
            return;
        }

        _container = new ContainerBuilder("gcr.io/google.com/cloudsdktool/google-cloud-cli:emulators")
            .WithCommand("gcloud", "beta", "emulators", "pubsub", "start", $"--host-port=0.0.0.0:{EmulatorPort}")
            .WithPortBinding(EmulatorPort, true)
            .WithWaitStrategy(Wait.ForUnixContainer().UntilMessageIsLogged("Server started, listening"))
            .Build();

        await _container.StartAsync(testContext.CancellationToken).ConfigureAwait(false);
        _host = $"localhost:{_container.GetMappedPublicPort(EmulatorPort)}";
        _brokerAvailable = true;
    }

    [ClassCleanup]
    public static async Task ClassCleanupAsync() {
        if(_container is not null) {
            await _container.DisposeAsync().ConfigureAwait(false);
        }
    }

    /// <inheritdoc />
    protected override Task<IMessageTransport> CreateTransportAsync(IMessageSerializer serializer, params IMessageTransportHandler[] handlers) {
        RequireBroker();

        var prefix = UniquePrefix();

        return Task.FromResult<IMessageTransport>(new GooglePubSubTransport(
            Options.Create(CreateOptions()),
            serializer,
            handlers,
            new TransportNamingConvention(prefix)));
    }

    [TestMethod]
    public async Task UnackedHandlerFailure_IsRedeliveredAfterRestartAsync() {
        // Arrange
        RequireBroker();
        var prefix = UniquePrefix();
        var options = CreateOptions();
        options.MaxDeliveryAttempts = 100;
        var namingConvention = new TransportNamingConvention(prefix);
        var failed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var first = new GooglePubSubTransport(Options.Create(options), CreateSerializer(), [new FailingHandler(failed)], namingConvention);
        await first.StartAsync(TestContext!.CancellationToken).ConfigureAwait(false);

        try {
            // Act: the handler fails and nacks; the message remains in the subscription.
            await first.PublishAsync(new TransportContractMessage("retry-me", 1), cancellationToken: TestContext.CancellationToken).ConfigureAwait(false);
            await failed.Task.WaitAsync(TimeSpan.FromSeconds(20), TestContext.CancellationToken).ConfigureAwait(false);
        }
        finally {
            await first.StopAsync(CancellationToken.None).ConfigureAwait(false);
        }

        var probe = new TransportProbe();
        var second = new GooglePubSubTransport(Options.Create(options), CreateSerializer(), [probe], namingConvention);
        await second.StartAsync(TestContext.CancellationToken).ConfigureAwait(false);

        try {
            await SpinUntilAsync(() => probe.Received.Count >= 1, "redelivery after restart", TestContext.CancellationToken).ConfigureAwait(false);
            var body = (TransportContractMessage?)CreateSerializer().Deserialize(probe.Received[0].Payload.Span, typeof(TransportContractMessage));

            // Assert
            MSTestAssertions.That(() => body.Should().Be(new TransportContractMessage("retry-me", 1)));
        }
        finally {
            await second.StopAsync(CancellationToken.None).ConfigureAwait(false);
        }
    }

    [TestMethod]
    public async Task CommittedMessage_IsNotRedeliveredAfterRestartAsync() {
        // Arrange
        RequireBroker();
        var prefix = UniquePrefix();
        var options = CreateOptions();
        var namingConvention = new TransportNamingConvention(prefix);
        var firstProbe = new TransportProbe();
        var first = new GooglePubSubTransport(Options.Create(options), CreateSerializer(), [firstProbe], namingConvention);
        await first.StartAsync(TestContext!.CancellationToken).ConfigureAwait(false);

        try {
            await first.PublishAsync(new TransportContractMessage("once", 1), cancellationToken: TestContext.CancellationToken).ConfigureAwait(false);
            await SpinUntilAsync(() => firstProbe.Received.Count >= 1, "first delivery", TestContext.CancellationToken).ConfigureAwait(false);
            await Task.Delay(250, TestContext.CancellationToken).ConfigureAwait(false);
        }
        finally {
            await first.StopAsync(CancellationToken.None).ConfigureAwait(false);
        }

        // Act: the subscription has acknowledged the message.
        var secondProbe = new TransportProbe();
        var second = new GooglePubSubTransport(Options.Create(options), CreateSerializer(), [secondProbe], namingConvention);
        await second.StartAsync(TestContext.CancellationToken).ConfigureAwait(false);

        try {
            await Task.Delay(1_000, TestContext.CancellationToken).ConfigureAwait(false);

            // Assert
            MSTestAssertions.That(() => secondProbe.Received.Should().BeEmpty());
        }
        finally {
            await second.StopAsync(CancellationToken.None).ConfigureAwait(false);
        }
    }

    [TestMethod]
    public async Task PoisonMessage_IsForwardedToTheDeadLetterTopicAsync() {
        // Arrange
        RequireBroker();
        var prefix = UniquePrefix();
        var options = CreateOptions();
        options.MaxDeliveryAttempts = 5;
        options.AckDeadlineSeconds = 10;
        var namingConvention = new TransportNamingConvention(prefix);
        var topicId = GooglePubSubTopology.TopicId(namingConvention.Describe(typeof(TransportContractMessage)).Topic);
        var deadLetterTopicId = GooglePubSubTopology.DeadLetterTopicId(topicId, options.DeadLetterTopicSuffix);
        var deadLetterSubscription = $"dlq-probe-{Guid.NewGuid():N}";
        var failed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var transport = new GooglePubSubTransport(Options.Create(options), CreateSerializer(), [new FailingHandler(failed)], namingConvention);
        await transport.StartAsync(TestContext!.CancellationToken).ConfigureAwait(false);

        try {
            var subscriber = CreateSubscriberClient();
            await subscriber.CreateSubscriptionAsync(
                new Subscription {
                    Name = SubscriptionName.FromProjectSubscription(ProjectId, deadLetterSubscription).ToString(),
                    Topic = TopicName.FromProjectTopic(ProjectId, deadLetterTopicId).ToString(),
                    AckDeadlineSeconds = 10,
                },
                TestContext.CancellationToken).ConfigureAwait(false);

            // Act
            await transport.PublishAsync(new TransportContractMessage("poison", 9), cancellationToken: TestContext.CancellationToken).ConfigureAwait(false);
            await failed.Task.WaitAsync(TimeSpan.FromSeconds(20), TestContext.CancellationToken).ConfigureAwait(false);
            var received = await PullDeadLetterAsync(subscriber, deadLetterSubscription, TestContext.CancellationToken).ConfigureAwait(false);
            var body = (TransportContractMessage?)CreateSerializer().Deserialize(received.Message.Data.ToByteArray(), typeof(TransportContractMessage));

            // Assert
            MSTestAssertions.That(() => body.Should().Be(new TransportContractMessage("poison", 9)));
        }
        finally {
            await transport.StopAsync(CancellationToken.None).ConfigureAwait(false);
        }
    }

    private static GooglePubSubTransportOptions CreateOptions() {
        var options = new GooglePubSubTransportOptions {
            ProjectId = ProjectId,
            EmulatorHost = _host ?? throw new InvalidOperationException("The Pub/Sub emulator is not available."),
            AckDeadlineSeconds = 10,
            ReadDelay = TimeSpan.FromMilliseconds(50),
            RetryDelay = TimeSpan.FromMilliseconds(100),
            ReadCount = 10,
            MaxDeliveryAttempts = 5,
        };
        options.Subscriptions.Add(new GooglePubSubSubscription { MessageType = typeof(TransportContractMessage) });

        return options;
    }

    private static SubscriberServiceApiClient CreateSubscriberClient() =>
        new SubscriberServiceApiClientBuilder {
            Endpoint = _host,
            ChannelCredentials = ChannelCredentials.Insecure,
            EmulatorDetection = EmulatorDetection.None,
        }.Build();

    private static async Task<ReceivedMessage> PullDeadLetterAsync(
        SubscriberServiceApiClient subscriber,
        string subscriptionId,
        CancellationToken cancellationToken) {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(45));
        var subscriptionName = SubscriptionName.FromProjectSubscription(ProjectId, subscriptionId);

        while(!timeout.IsCancellationRequested) {
            var response = await subscriber.PullAsync(subscriptionName, 10, timeout.Token).ConfigureAwait(false);

            if(response.ReceivedMessages.Count > 0) {
                return response.ReceivedMessages[0];
            }

            await Task.Delay(100, timeout.Token).ConfigureAwait(false);
        }

        throw new TimeoutException("The dead-letter message was not received.");
    }

    private static string UniquePrefix() =>
        $"cqrs91-{Interlocked.Increment(ref _transportCounter)}-{Guid.NewGuid():N}";

    private static JsonMessageSerializer CreateSerializer() =>
        new(Options.Create(new JsonMessageSerializerOptions()));

    private static void RequireBroker() {
        if(!_brokerAvailable || string.IsNullOrWhiteSpace(_host)) {
            MSTestAssertions.That(() => throw new AssertInconclusiveException("No Pub/Sub emulator is available; set PUBSUB_EMULATOR_HOST or start Docker."));
        }
    }

    private static async Task SpinUntilAsync(Func<bool> condition, string what, CancellationToken cancellationToken, int timeoutMilliseconds = 30_000) {
        var deadline = Environment.TickCount64 + timeoutMilliseconds;

        while(!condition()) {
            if(Environment.TickCount64 > deadline) {
                break;
            }

            await Task.Delay(100, cancellationToken).ConfigureAwait(false);
        }

        MSTestAssertions.That(() => condition().Should().BeTrue($"timed out waiting for: {what}"));
    }

    private sealed class FailingHandler(TaskCompletionSource failed) : IMessageTransportHandler {
        public Task HandleAsync(TransportEnvelope envelope, CancellationToken cancellationToken = default) {
            failed.TrySetResult();

            throw new InvalidOperationException("poison message");
        }
    }
}
