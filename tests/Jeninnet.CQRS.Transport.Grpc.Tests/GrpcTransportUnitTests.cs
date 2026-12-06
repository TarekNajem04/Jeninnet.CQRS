//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//
namespace Jeninnet.CQRS.Transport.Grpc.Tests;

/// <summary>Broker-free gRPC tests: envelope mapping, options, and registration.</summary>
[TestClass]
public sealed class GrpcTransportUnitTests {
    [TestMethod]
    public void Mapper_RoundTripsTheEnvelope() {
        // Arrange
        var timestamp = new DateTimeOffset(2026, 12, 6, 10, 0, 0, TimeSpan.Zero);
        var envelope = new TransportEnvelope(
            "message-1",
            "Contract.Type",
            "application/json",
            new byte[] { 1, 2, 3 },
            "correlation-1",
            "causation-1",
            "tenant-1",
            "partition-1",
            timestamp,
            new Dictionary<string, string>(StringComparer.Ordinal) { ["trace"] = "abc" },
            new TransportTopology("subject", "subject", "subject", "subject"),
            TransportDeliveryMode.Publish) {
            MessageVersion = 3,
        };

        // Act
        var request = GrpcProtocolMapper.ToRequest(envelope);
        var roundTripped = GrpcProtocolMapper.FromRequest(request);

        // Assert
        MSTestAssertions.That(() => roundTripped.MessageId.Should().Be("message-1"));
        MSTestAssertions.That(() => roundTripped.MessageType.Should().Be("Contract.Type"));
        MSTestAssertions.That(() => roundTripped.ContentType.Should().Be("application/json"));
        MSTestAssertions.That(() => roundTripped.Payload.ToArray().Should().Equal([1, 2, 3]));
        MSTestAssertions.That(() => roundTripped.CorrelationId.Should().Be("correlation-1"));
        MSTestAssertions.That(() => roundTripped.CausationId.Should().Be("causation-1"));
        MSTestAssertions.That(() => roundTripped.TenantId.Should().Be("tenant-1"));
        MSTestAssertions.That(() => roundTripped.PartitionKey.Should().Be("partition-1"));
        MSTestAssertions.That(() => roundTripped.Timestamp.Should().Be(timestamp));
        MSTestAssertions.That(() => roundTripped.Headers["trace"].Should().Be("abc"));
        MSTestAssertions.That(() => roundTripped.Topology.Topic.Should().Be("subject"));
        MSTestAssertions.That(() => roundTripped.DeliveryMode.Should().Be(TransportDeliveryMode.Publish));
        MSTestAssertions.That(() => roundTripped.MessageVersion.Should().Be(3));
    }

    [TestMethod]
    public void InvalidAddress_IsRejectedWhenTheTransportIsConstructed() {
        // Arrange
        var options = new GrpcTransportOptions { Address = "not-a-url" };

        // Act
        var thrown = Capture(() => _ = new GrpcTransport(
            Options.Create(options),
            CreateSerializer(),
            [],
            new TransportNamingConvention()));

        // Assert
        MSTestAssertions.That(() => thrown.Should().BeOfType<ArgumentException>());
    }

    [TestMethod]
    public void InvalidDeadline_IsRejectedWhenTheTransportIsConstructed() {
        // Arrange
        var options = new GrpcTransportOptions { Deadline = TimeSpan.Zero };

        // Act
        var thrown = Capture(() => _ = new GrpcTransport(
            Options.Create(options),
            CreateSerializer(),
            [],
            new TransportNamingConvention()));

        // Assert
        MSTestAssertions.That(() => thrown.Should().BeOfType<ArgumentOutOfRangeException>());
    }

    [TestMethod]
    public void AddCqrsGrpcServer_RegistersTheRegistryAndService() {
        // Arrange
        var services = new ServiceCollection();
        services.AddLogging();

        // Act
        services.AddCqrsGrpcServer();
        using var provider = services.BuildServiceProvider();

        // Assert
        MSTestAssertions.That(() => provider.GetService<GrpcSubscriptionRegistry>().Should().NotBeNull());
        MSTestAssertions.That(() => provider.GetService<CqrsGrpcService>().Should().NotBeNull());
    }

    [TestMethod]
    public async Task Start_WithoutAServer_TimesOutAndReleasesTheTransportAsync() {
        // Arrange
        var options = new GrpcTransportOptions {
            Address = "http://127.0.0.1:1",
            ConnectTimeout = TimeSpan.FromMilliseconds(500),
            RetryDelay = TimeSpan.FromMilliseconds(50),
        };
        options.Subscriptions.Add(new GrpcSubscription { MessageType = typeof(TransportContractMessage) });
        var transport = new GrpcTransport(
            Options.Create(options),
            CreateSerializer(),
            [new TransportProbe()],
            new TransportNamingConvention("cqrs88-unreachable"));

        // Act
        var thrown = await CaptureAsync(() => transport.StartAsync(CancellationToken.None)).ConfigureAwait(false);
        await transport.DisposeAsync().ConfigureAwait(false);

        // Assert
        MSTestAssertions.That(() => (thrown is TimeoutException).Should().BeTrue());
    }

    [TestMethod]
    public async Task StaleSubscriptionCleanup_DoesNotRemoveTheReplacementAsync() {
        // Arrange
        var registry = new GrpcSubscriptionRegistry();
        var key = GrpcSubscriptionRegistry.Key("Contract.Type", "subject");
        var oldWriter = new RecordingStreamWriter();
        var stale = registry.Register(key, "subscriber", oldWriter);
        var newWriter = new RecordingStreamWriter();
        _ = registry.Register(key, "subscriber", newWriter);

        // Act
        registry.Unregister(key, stale);
        var accepted = await registry.SendAsync(
            key,
            new TransportRequest { MessageType = "Contract.Type", Subject = "subject" },
            CancellationToken.None).ConfigureAwait(false);

        // Assert
        MSTestAssertions.That(() => accepted.Should().BeTrue());
        MSTestAssertions.That(() => oldWriter.Messages.Should().BeEmpty());
        MSTestAssertions.That(() => newWriter.Messages.Count.Should().Be(1));
    }

    private sealed class RecordingStreamWriter : IServerStreamWriter<TransportMessage> {
        public List<TransportMessage> Messages { get; } = [];

        public WriteOptions? WriteOptions { get; set; }

        public Task WriteAsync(TransportMessage message) {
            Messages.Add(message);

            return Task.CompletedTask;
        }
    }

    private static JsonMessageSerializer CreateSerializer() =>
        new(Options.Create(new JsonMessageSerializerOptions()));

    private static Exception? Capture(Action action) {
        try {
            action();

            return null;
        }
        catch(Exception exception) {
            return exception;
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
