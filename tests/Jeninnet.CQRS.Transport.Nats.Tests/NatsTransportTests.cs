//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//
namespace Jeninnet.CQRS.Transport.Nats.Tests;

/// <summary>
/// NATS JetStream adapter tests: the shared transport contract plus durable redelivery, committed
/// no-redelivery, and the explicit dead-letter path. The suite uses a Testcontainers NATS server
/// when Docker is available or an external server supplied through <c>JENINNET_NATS_URL</c>. The
/// unit tests in <see cref="NatsTransportUnitTests"/> run without a broker.
/// </summary>
[TestClass]
public sealed class NatsTransportTests : TransportContractTests {
    private static NatsContainer? _container;
    private static string? _url;
    private static bool _brokerAvailable;
    private static int _transportCounter;

    [ClassInitialize]
    public static async Task ClassInitializeAsync(TestContext testContext) {
        var externalUrl = Environment.GetEnvironmentVariable("JENINNET_NATS_URL");

        if(!string.IsNullOrWhiteSpace(externalUrl)) {
            _url = externalUrl;
            _brokerAvailable = true;

            return;
        }

        if(!await DockerAvailability.IsAvailableAsync(testContext.CancellationToken).ConfigureAwait(false)) {
            return;
        }

        _container = new NatsBuilder("nats:2.11").Build();
        await _container.StartAsync(testContext.CancellationToken).ConfigureAwait(false);
        _url = $"nats://{_container.Hostname}:{_container.GetMappedPublicPort(NatsBuilder.NatsClientPort)}";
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

        return Task.FromResult<IMessageTransport>(new NatsTransport(
            Options.Create(CreateOptions(prefix)),
            serializer,
            handlers,
            new TransportNamingConvention(prefix)));
    }

    [TestMethod]
    public async Task UnackedHandlerFailure_IsRedeliveredAfterRestartAsync() {
        // Arrange
        RequireBroker();
        var prefix = UniquePrefix();
        var options = CreateOptions(prefix);
        options.NakDelay = TimeSpan.FromSeconds(2);
        options.MaxDeliveryAttempts = 10;
        var namingConvention = new TransportNamingConvention(prefix);
        var failed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var first = new NatsTransport(Options.Create(options), CreateSerializer(), [new FailingHandler(failed)], namingConvention);
        await first.StartAsync(TestContext!.CancellationToken).ConfigureAwait(false);

        try {
            // Act: the handler fails; the delivery is naked and remains unacknowledged.
            await first.PublishAsync(new TransportContractMessage("retry-me", 1), cancellationToken: TestContext.CancellationToken).ConfigureAwait(false);
            await failed.Task.WaitAsync(TimeSpan.FromSeconds(20), TestContext.CancellationToken).ConfigureAwait(false);
        }
        finally {
            await first.StopAsync(CancellationToken.None).ConfigureAwait(false);
        }

        // A fresh transport with the same durable consumer resumes the unacknowledged delivery.
        var probe = new TransportProbe();
        var second = new NatsTransport(Options.Create(options), CreateSerializer(), [probe], namingConvention);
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
        var options = CreateOptions(prefix);
        var namingConvention = new TransportNamingConvention(prefix);
        var firstProbe = new TransportProbe();
        var first = new NatsTransport(Options.Create(options), CreateSerializer(), [firstProbe], namingConvention);
        await first.StartAsync(TestContext!.CancellationToken).ConfigureAwait(false);

        try {
            await first.PublishAsync(new TransportContractMessage("once", 1), cancellationToken: TestContext.CancellationToken).ConfigureAwait(false);
            await SpinUntilAsync(() => firstProbe.Received.Count >= 1, "first delivery", TestContext.CancellationToken).ConfigureAwait(false);
        }
        finally {
            await first.StopAsync(CancellationToken.None).ConfigureAwait(false);
        }

        // Act: the same durable consumer has acknowledged the message.
        var secondProbe = new TransportProbe();
        var second = new NatsTransport(Options.Create(options), CreateSerializer(), [secondProbe], namingConvention);
        await second.StartAsync(TestContext.CancellationToken).ConfigureAwait(false);

        try {
            await Task.Delay(2_000, TestContext.CancellationToken).ConfigureAwait(false);

            // Assert
            MSTestAssertions.That(() => secondProbe.Received.Should().BeEmpty());
        }
        finally {
            await second.StopAsync(CancellationToken.None).ConfigureAwait(false);
        }
    }

    [TestMethod]
    public async Task PoisonMessage_IsDeadLetteredAsync() {
        // Arrange
        RequireBroker();
        var prefix = UniquePrefix();
        var options = CreateOptions(prefix);
        options.MaxDeliveryAttempts = 1;
        options.NakDelay = TimeSpan.FromMilliseconds(50);
        var namingConvention = new TransportNamingConvention(prefix);
        var subject = namingConvention.Describe(typeof(TransportContractMessage)).Topic;
        var deadLetterSubject = NatsTransportTopology.DeadLetterSubject(subject, options.DeadLetterSubjectSuffix);
        var stream = NatsTransportTopology.StreamName(subject);
        var failed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var transport = new NatsTransport(Options.Create(options), CreateSerializer(), [new FailingHandler(failed)], namingConvention);
        await transport.StartAsync(TestContext!.CancellationToken).ConfigureAwait(false);

        try {
            // Act
            await transport.PublishAsync(new TransportContractMessage("poison", 9), cancellationToken: TestContext.CancellationToken).ConfigureAwait(false);
            await failed.Task.WaitAsync(TimeSpan.FromSeconds(20), TestContext.CancellationToken).ConfigureAwait(false);
            var deadLetter = await ReadDeadLetterAsync(stream, deadLetterSubject, TestContext.CancellationToken).ConfigureAwait(false);
            var body = (TransportContractMessage?)CreateSerializer().Deserialize((deadLetter.Data ?? []).AsSpan(), typeof(TransportContractMessage));

            // Assert
            MSTestAssertions.That(() => body.Should().Be(new TransportContractMessage("poison", 9)));
            MSTestAssertions.That(() => deadLetter.Headers!["x-cqrs-dead-letter"].ToString().Should().Be("true"));
            MSTestAssertions.That(() => deadLetter.Headers![DeadLetterOriginalSubject].ToString().Should().Be(subject));
        }
        finally {
            await transport.StopAsync(CancellationToken.None).ConfigureAwait(false);
        }
    }

    [TestMethod]
    public void AddCqrsNats_RegistersTheTransportAndSelectsExternalMode() {
        // Arrange
        var services = new ServiceCollection();

        // Act
        services.AddCqrsNats(static options => options.Subscriptions.Add(new NatsSubscription { MessageType = typeof(TransportContractMessage) }));
        using var provider = services.BuildServiceProvider();
        var transport = provider.GetRequiredService<IMessageTransport>();
        var mode = provider.GetRequiredService<IOptions<CqrsTransportOptions>>().Value.Mode;
        var hostedServices = provider.GetServices<Microsoft.Extensions.Hosting.IHostedService>().ToList();

        // Assert
        MSTestAssertions.That(() => transport.Should().BeOfType<NatsTransport>());
        MSTestAssertions.That(() => mode.Should().Be(CqrsTransportMode.External));
        MSTestAssertions.That(() => hostedServices.Should().NotBeEmpty("the transport must start and stop with the host"));
    }

    private const string DeadLetterOriginalSubject = "x-cqrs-original-subject";

    private static async Task<INatsJSMsg<byte[]>> ReadDeadLetterAsync(string stream, string subject, CancellationToken cancellationToken) {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(20));

        await using var connection = new NatsConnection(new NatsOpts {
            Url = _url!,
            ConnectTimeout = TimeSpan.FromSeconds(5),
        });
        await connection.ConnectAsync().ConfigureAwait(false);
        var jetStream = new NatsJSContext(connection);
        var consumer = await jetStream.CreateOrUpdateConsumerAsync(
            stream,
            new ConsumerConfig($"dlq-probe-{Guid.NewGuid():N}") {
                AckPolicy = ConsumerConfigAckPolicy.Explicit,
                FilterSubject = subject,
                DeliverPolicy = ConsumerConfigDeliverPolicy.All,
            },
            timeout.Token).ConfigureAwait(false);

        await foreach(var message in consumer.ConsumeAsync<byte[]>(opts: new NatsJSConsumeOpts { MaxMsgs = 1 }, cancellationToken: timeout.Token).ConfigureAwait(false)) {
            await message.AckAsync(cancellationToken: CancellationToken.None).ConfigureAwait(false);

            return message;
        }

        throw new TimeoutException("The dead-letter message was not received.");
    }

    private static NatsTransportOptions CreateOptions(string prefix) {
        var options = new NatsTransportOptions {
            Url = _url ?? throw new InvalidOperationException("The NATS container is not available."),
            Name = "jeninnet-cqrs-nats-tests",
            AckWait = TimeSpan.FromSeconds(5),
            NakDelay = TimeSpan.FromMilliseconds(100),
            MaxDeliveryAttempts = 5,
            PrefetchCount = 10,
            RetryDelay = TimeSpan.FromMilliseconds(50),
        };
        options.Subscriptions.Add(new NatsSubscription { MessageType = typeof(TransportContractMessage) });

        return options;
    }

    private static string UniquePrefix() =>
        $"cqrs89-{Interlocked.Increment(ref _transportCounter)}-{Guid.NewGuid():N}".ToLowerInvariant();

    private static JsonMessageSerializer CreateSerializer() =>
        new(Options.Create(new JsonMessageSerializerOptions()));

    private static void RequireBroker() {
        if(!_brokerAvailable || string.IsNullOrWhiteSpace(_url)) {
            Assert.Inconclusive("No NATS server is available; set JENINNET_NATS_URL or start Docker.");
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
