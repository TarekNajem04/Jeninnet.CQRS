//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//
namespace Jeninnet.CQRS.Transport.Redis.Tests;

/// <summary>
/// Redis Streams adapter tests: the shared transport contract plus pending-entry recovery,
/// committed no-redelivery, and the explicit dead-letter stream. The suite uses a Testcontainers
/// Redis server when Docker is available or an external server supplied through
/// <c>JENINNET_REDIS_URL</c>. The unit tests in <see cref="RedisTransportUnitTests"/> run without a
/// broker.
/// </summary>
[TestClass]
public sealed class RedisTransportTests : TransportContractTests {
    private static RedisContainer? _container;
    private static string? _connectionString;
    private static bool _brokerAvailable;
    private static int _transportCounter;

    [ClassInitialize]
    public static async Task ClassInitializeAsync(TestContext testContext) {
        var externalConnectionString = Environment.GetEnvironmentVariable("JENINNET_REDIS_URL");

        if(!string.IsNullOrWhiteSpace(externalConnectionString)) {
            _connectionString = externalConnectionString;
            _brokerAvailable = true;

            return;
        }

        if(!await DockerAvailability.IsAvailableAsync(testContext.CancellationToken).ConfigureAwait(false)) {
            return;
        }

        _container = new RedisBuilder("redis:7.4").Build();
        await _container.StartAsync(testContext.CancellationToken).ConfigureAwait(false);
        _connectionString = _container.GetConnectionString();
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

        return Task.FromResult<IMessageTransport>(new RedisTransport(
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
        options.ClaimIdleTime = TimeSpan.FromMilliseconds(200);
        options.RecoveryInterval = TimeSpan.FromMilliseconds(100);
        options.MaxDeliveryAttempts = 10;
        var namingConvention = new TransportNamingConvention(prefix);
        var failed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var first = new RedisTransport(Options.Create(options), CreateSerializer(), [new FailingHandler(failed)], namingConvention);
        await first.StartAsync(TestContext!.CancellationToken).ConfigureAwait(false);

        try {
            // Act: the handler fails; the entry stays pending and unacknowledged.
            await first.PublishAsync(new TransportContractMessage("retry-me", 1), cancellationToken: TestContext.CancellationToken).ConfigureAwait(false);
            await failed.Task.WaitAsync(TimeSpan.FromSeconds(20), TestContext.CancellationToken).ConfigureAwait(false);
        }
        finally {
            await first.StopAsync(CancellationToken.None).ConfigureAwait(false);
        }

        // A fresh transport with the same consumer group recovers the pending entry.
        var probe = new TransportProbe();
        var second = new RedisTransport(Options.Create(options), CreateSerializer(), [probe], namingConvention);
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
        var first = new RedisTransport(Options.Create(options), CreateSerializer(), [firstProbe], namingConvention);
        await first.StartAsync(TestContext!.CancellationToken).ConfigureAwait(false);

        try {
            await first.PublishAsync(new TransportContractMessage("once", 1), cancellationToken: TestContext.CancellationToken).ConfigureAwait(false);
            await SpinUntilAsync(() => firstProbe.Received.Count >= 1, "first delivery", TestContext.CancellationToken).ConfigureAwait(false);
            await Task.Delay(200, TestContext.CancellationToken).ConfigureAwait(false);
        }
        finally {
            await first.StopAsync(CancellationToken.None).ConfigureAwait(false);
        }

        // Act: the same consumer group has acknowledged the entry.
        var secondProbe = new TransportProbe();
        var second = new RedisTransport(Options.Create(options), CreateSerializer(), [secondProbe], namingConvention);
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
    public async Task PoisonMessage_IsDeadLetteredAsync() {
        // Arrange
        RequireBroker();
        var prefix = UniquePrefix();
        var options = CreateOptions(prefix);
        options.MaxDeliveryAttempts = 1;
        options.ClaimIdleTime = TimeSpan.FromMilliseconds(100);
        options.RecoveryInterval = TimeSpan.FromMilliseconds(50);
        var namingConvention = new TransportNamingConvention(prefix);
        var stream = namingConvention.Describe(typeof(TransportContractMessage)).Topic;
        var deadLetterStream = RedisTransportTopology.DeadLetterStream(stream, options.DeadLetterStreamSuffix);
        var failed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var transport = new RedisTransport(Options.Create(options), CreateSerializer(), [new FailingHandler(failed)], namingConvention);
        await transport.StartAsync(TestContext!.CancellationToken).ConfigureAwait(false);

        try {
            // Act
            await transport.PublishAsync(new TransportContractMessage("poison", 9), cancellationToken: TestContext.CancellationToken).ConfigureAwait(false);
            await failed.Task.WaitAsync(TimeSpan.FromSeconds(20), TestContext.CancellationToken).ConfigureAwait(false);
            var deadLetter = await ReadDeadLetterAsync(deadLetterStream, TestContext.CancellationToken).ConfigureAwait(false);
            var body = (TransportContractMessage?)CreateSerializer().Deserialize((((byte[]?)deadLetter[RedisTransportWire.PayloadField]) ?? []).AsSpan(), typeof(TransportContractMessage));

            // Assert
            MSTestAssertions.That(() => body.Should().Be(new TransportContractMessage("poison", 9)));
            MSTestAssertions.That(() => deadLetter["header:" + RedisTransportWire.DeadLetterHeader].ToString().Should().Be("true"));
            MSTestAssertions.That(() => deadLetter["header:" + RedisTransportWire.DeadLetterOriginalStreamHeader].ToString().Should().Be(stream));
        }
        finally {
            await transport.StopAsync(CancellationToken.None).ConfigureAwait(false);
        }
    }

    [TestMethod]
    public async Task ClaimedFailure_IsDeadLetteredAfterTheConfiguredAttemptsAsync() {
        // Arrange
        RequireBroker();
        var prefix = UniquePrefix();
        var options = CreateOptions(prefix);
        options.MaxDeliveryAttempts = 2;
        options.ClaimIdleTime = TimeSpan.FromMilliseconds(150);
        options.RecoveryInterval = TimeSpan.FromMilliseconds(50);
        var namingConvention = new TransportNamingConvention(prefix);
        var stream = namingConvention.Describe(typeof(TransportContractMessage)).Topic;
        var deadLetterStream = RedisTransportTopology.DeadLetterStream(stream, options.DeadLetterStreamSuffix);
        var failed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var transport = new RedisTransport(Options.Create(options), CreateSerializer(), [new FailingHandler(failed)], namingConvention);
        await transport.StartAsync(TestContext!.CancellationToken).ConfigureAwait(false);

        try {
            // Act: the first failure stays pending; the claim increments the attempt and dead-letters.
            await transport.PublishAsync(new TransportContractMessage("claimed-poison", 11), cancellationToken: TestContext.CancellationToken).ConfigureAwait(false);
            await failed.Task.WaitAsync(TimeSpan.FromSeconds(20), TestContext.CancellationToken).ConfigureAwait(false);
            var deadLetter = await ReadDeadLetterAsync(deadLetterStream, TestContext.CancellationToken).ConfigureAwait(false);
            var body = (TransportContractMessage?)CreateSerializer().Deserialize((((byte[]?)deadLetter[RedisTransportWire.PayloadField]) ?? []).AsSpan(), typeof(TransportContractMessage));

            // Assert
            MSTestAssertions.That(() => body.Should().Be(new TransportContractMessage("claimed-poison", 11)));
            MSTestAssertions.That(() => deadLetter["header:" + RedisTransportWire.DeliveryAttemptsHeader].ToString().Should().Be("2"));
        }
        finally {
            await transport.StopAsync(CancellationToken.None).ConfigureAwait(false);
        }
    }

    [TestMethod]
    public void AddCqrsRedis_RegistersTheTransportAndSelectsExternalMode() {
        // Arrange
        var services = new ServiceCollection();

        // Act
        services.AddCqrsRedis(static options => options.Subscriptions.Add(new RedisSubscription { MessageType = typeof(TransportContractMessage) }));
        using var provider = services.BuildServiceProvider();
        var transport = provider.GetRequiredService<IMessageTransport>();
        var mode = provider.GetRequiredService<IOptions<CqrsTransportOptions>>().Value.Mode;
        var hostedServices = provider.GetServices<Microsoft.Extensions.Hosting.IHostedService>().ToList();

        // Assert
        MSTestAssertions.That(() => transport.Should().BeOfType<RedisTransport>());
        MSTestAssertions.That(() => mode.Should().Be(CqrsTransportMode.External));
        MSTestAssertions.That(() => hostedServices.Should().NotBeEmpty("the transport must start and stop with the host"));
    }

    private static RedisTransportOptions CreateOptions(string prefix) {
        var options = new RedisTransportOptions {
            ConnectionString = _connectionString ?? throw new InvalidOperationException("The Redis container is not available."),
            ConnectTimeout = TimeSpan.FromSeconds(5),
            ClaimIdleTime = TimeSpan.FromSeconds(2),
            RecoveryInterval = TimeSpan.FromMilliseconds(250),
            ReadDelay = TimeSpan.FromMilliseconds(50),
            RetryDelay = TimeSpan.FromMilliseconds(100),
            ReadCount = 10,
            MaxDeliveryAttempts = 5,
        };
        options.Subscriptions.Add(new RedisSubscription { MessageType = typeof(TransportContractMessage) });

        return options;
    }

    private static string UniquePrefix() =>
        $"cqrs90-{Interlocked.Increment(ref _transportCounter)}-{Guid.NewGuid():N}".ToLowerInvariant();

    private static JsonMessageSerializer CreateSerializer() =>
        new(Options.Create(new JsonMessageSerializerOptions()));

    private static void RequireBroker() {
        if(!_brokerAvailable || string.IsNullOrWhiteSpace(_connectionString)) {
            Assert.Inconclusive("No Redis server is available; set JENINNET_REDIS_URL or start Docker.");
        }
    }

    private static async Task<StreamEntry> ReadDeadLetterAsync(string stream, CancellationToken cancellationToken) {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(20));

        await using var connection = await ConnectionMultiplexer.ConnectAsync(_connectionString!).ConfigureAwait(false);
        var database = connection.GetDatabase();

        while(!timeout.IsCancellationRequested) {
            var entries = await database.StreamRangeAsync(stream, "-", "+", 10).ConfigureAwait(false);

            if(entries is { Length: > 0 }) {
                return entries[0];
            }

            await Task.Delay(100, timeout.Token).ConfigureAwait(false);
        }

        throw new TimeoutException("The dead-letter entry was not received.");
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
