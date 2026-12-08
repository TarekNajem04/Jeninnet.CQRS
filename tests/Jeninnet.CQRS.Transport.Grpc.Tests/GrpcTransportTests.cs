//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//
namespace Jeninnet.CQRS.Transport.Grpc.Tests;

/// <summary>
/// gRPC adapter tests: the shared transport contract plus cancellation, deadline mapping, and the
/// no-subscriber error path. The suite hosts Kestrel over cleartext HTTP/2, so it needs no Docker.
/// </summary>
[TestClass]
public sealed class GrpcTransportTests : TransportContractTests {
    private static WebApplication? _host;
    private static string? _address;
    private static int _transportCounter;

    [ClassInitialize]
    public static async Task ClassInitializeAsync(TestContext testContext) {
        AppContext.SetSwitch("System.Net.Http.SocketsHttpHandler.Http2UnencryptedSupport", true);

        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = Environments.Development });
        builder.WebHost.ConfigureKestrel(static options =>
            options.Listen(IPAddress.Loopback, 0, static listen => listen.Protocols = HttpProtocols.Http2));
        builder.Services.AddCqrsGrpcServer();

        var host = builder.Build();
        host.Use(async (context, next) => {
            if(context.Request.Headers.ContainsKey("x-test-delay")) {
                await Task.Delay(500, context.RequestAborted).ConfigureAwait(false);
            }

            await next(context).ConfigureAwait(false);
        });
        host.MapCqrsGrpc(allowAnonymous: true);
        await host.StartAsync(testContext.CancellationToken).ConfigureAwait(false);

        _address = host.Services.GetRequiredService<IServer>()
            .Features.Get<IServerAddressesFeature>()!
            .Addresses
            .First();
        _host = host;
    }

    [ClassCleanup]
    public static async Task ClassCleanupAsync() {
        if(_host is not null) {
            await _host.StopAsync().ConfigureAwait(false);
            await _host.DisposeAsync().ConfigureAwait(false);
        }
    }

    /// <inheritdoc />
    protected override Task<IMessageTransport> CreateTransportAsync(IMessageSerializer serializer, params IMessageTransportHandler[] handlers) {
        RequireHost();

        var prefix = UniquePrefix();

        return Task.FromResult<IMessageTransport>(new GrpcTransport(
            Options.Create(CreateOptions(prefix)),
            serializer,
            handlers,
            new TransportNamingConvention(prefix)));
    }

    [TestMethod]
    public async Task Cancellation_PropagatesToTheCallerAsync() {
        // Arrange
        RequireHost();
        var probe = new TransportProbe();
        var transport = await CreateTransportAsync(CreateSerializer(), probe).ConfigureAwait(false);
        await transport.StartAsync(TestContext!.CancellationToken).ConfigureAwait(false);

        try {
            using var cancellation = new CancellationTokenSource();
            cancellation.Cancel();

            // Act
            var thrown = await CaptureAsync(() =>
                transport.SendAsync(
                    new TransportContractMessage("cancelled", 1),
                    cancellationToken: cancellation.Token)).ConfigureAwait(false);

            // Assert
            MSTestAssertions.That(() => (thrown is OperationCanceledException).Should().BeTrue());
        }
        finally {
            await transport.StopAsync(CancellationToken.None).ConfigureAwait(false);
        }
    }

    [TestMethod]
    public async Task Deadline_IsMappedToATransportExceptionAsync() {
        // Arrange
        RequireHost();
        var prefix = UniquePrefix();
        var options = CreateOptions(prefix);
        options.Deadline = TimeSpan.FromMilliseconds(100);
        options.Metadata["x-test-delay"] = "1";
        var transport = new GrpcTransport(
            Options.Create(options),
            CreateSerializer(),
            [new TransportProbe()],
            new TransportNamingConvention(prefix));
        await transport.StartAsync(TestContext!.CancellationToken).ConfigureAwait(false);

        try {
            // Act
            var thrown = await CaptureAsync(() =>
                transport.SendAsync(
                    new TransportContractMessage("deadline", 2),
                    cancellationToken: TestContext.CancellationToken)).ConfigureAwait(false);

            // Assert
            MSTestAssertions.That(() => thrown.Should().BeOfType<GrpcTransportException>());
            MSTestAssertions.That(() => ((GrpcTransportException)thrown!).StatusCode.Should().Be(StatusCode.DeadlineExceeded));
        }
        finally {
            await transport.StopAsync(CancellationToken.None).ConfigureAwait(false);
        }
    }

    [TestMethod]
    public async Task SendWithoutASubscriber_IsMappedToATransportExceptionAsync() {
        // Arrange
        RequireHost();
        var prefix = UniquePrefix();
        var transport = new GrpcTransport(
            Options.Create(CreateOptions(prefix)),
            CreateSerializer(),
            [],
            new TransportNamingConvention(prefix));
        await transport.StartAsync(TestContext!.CancellationToken).ConfigureAwait(false);

        try {
            // Act
            var thrown = await CaptureAsync(() =>
                transport.SendAsync(
                    new TransportContractMessage("nobody", 3),
                    cancellationToken: TestContext.CancellationToken)).ConfigureAwait(false);

            // Assert
            MSTestAssertions.That(() => thrown.Should().BeOfType<GrpcTransportException>());
            MSTestAssertions.That(() => ((GrpcTransportException)thrown!).StatusCode.Should().Be(StatusCode.FailedPrecondition));
        }
        finally {
            await transport.StopAsync(CancellationToken.None).ConfigureAwait(false);
        }
    }

    [TestMethod]
    public async Task PublishWithoutASubscriber_IsASuccessfulNoOpAsync() {
        // Arrange
        RequireHost();
        var prefix = UniquePrefix();
        var transport = new GrpcTransport(
            Options.Create(CreateOptions(prefix)),
            CreateSerializer(),
            [],
            new TransportNamingConvention(prefix));
        await transport.StartAsync(TestContext!.CancellationToken).ConfigureAwait(false);

        try {
            // Act
            var thrown = await CaptureAsync(() =>
                transport.PublishAsync(
                    new TransportContractMessage("broadcast", 4),
                    cancellationToken: TestContext.CancellationToken)).ConfigureAwait(false);

            // Assert
            MSTestAssertions.That(() => (thrown is null).Should().BeTrue());
        }
        finally {
            await transport.StopAsync(CancellationToken.None).ConfigureAwait(false);
        }
    }

    [TestMethod]
    public void AddCqrsGrpcClient_RegistersTheTransportAndSelectsExternalMode() {
        // Arrange
        var services = new ServiceCollection();

        // Act
        services.AddCqrsGrpcClient(static options => options.Subscriptions.Add(new GrpcSubscription { MessageType = typeof(TransportContractMessage) }));
        using var provider = services.BuildServiceProvider();
        var transport = provider.GetRequiredService<IMessageTransport>();
        var mode = provider.GetRequiredService<IOptions<CqrsTransportOptions>>().Value.Mode;
        var hostedServices = provider.GetServices<Microsoft.Extensions.Hosting.IHostedService>().ToList();

        // Assert
        MSTestAssertions.That(() => transport.Should().BeOfType<GrpcTransport>());
        MSTestAssertions.That(() => mode.Should().Be(CqrsTransportMode.External));
        MSTestAssertions.That(() => hostedServices.Should().NotBeEmpty("the transport must start and stop with the host"));
    }

    private static GrpcTransportOptions CreateOptions(string prefix) {
        var options = new GrpcTransportOptions {
            Address = _address ?? throw new InvalidOperationException("The gRPC test host is not available."),
            SubscriberId = prefix,
            Deadline = TimeSpan.FromSeconds(10),
            ConnectTimeout = TimeSpan.FromSeconds(10),
            RetryDelay = TimeSpan.FromMilliseconds(100),
            ConfigureChannel = static channel => channel.HttpHandler = new SocketsHttpHandler(),
        };
        options.Subscriptions.Add(new GrpcSubscription { MessageType = typeof(TransportContractMessage) });

        return options;
    }

    private static string UniquePrefix() =>
        $"cqrs88-{Interlocked.Increment(ref _transportCounter)}-{Guid.NewGuid():N}".ToLowerInvariant();

    private static JsonMessageSerializer CreateSerializer() =>
        new(Options.Create(new JsonMessageSerializerOptions()));

    private static void RequireHost() {
        if(string.IsNullOrWhiteSpace(_address) || _host is null) {
            Assert.Inconclusive("The gRPC test host is not available.");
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
}
