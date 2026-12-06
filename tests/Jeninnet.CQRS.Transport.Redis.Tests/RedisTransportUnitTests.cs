//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//
namespace Jeninnet.CQRS.Transport.Redis.Tests;

/// <summary>Broker-free Redis tests: naming, delivery policy, wire mapping, options, and DI.</summary>
[TestClass]
public sealed class RedisTransportUnitTests {
    [TestMethod]
    public void Topology_ProducesStableGroupAndDeadLetterNames() {
        // Act
        var group = RedisTransportTopology.ConsumerGroup("cqrs.Orders.OrderPlaced", 2);
        var deadLetter = RedisTransportTopology.DeadLetterStream("cqrs.Orders.OrderPlaced", ".dlq");
        var normalized = RedisTransportTopology.DeadLetterStream("cqrs.Orders.OrderPlaced", "dlq");

        // Assert
        MSTestAssertions.That(() => group.Should().Be("cqrs.Orders.OrderPlaced:cg:2"));
        MSTestAssertions.That(() => deadLetter.Should().Be("cqrs.Orders.OrderPlaced.dlq"));
        MSTestAssertions.That(() => normalized.Should().Be("cqrs.Orders.OrderPlaced.dlq"));
    }

    [TestMethod]
    public void DeliveryPolicy_UsesThePendingDeliveryCountAsTheAttempt() {
        // Assert
        MSTestAssertions.That(() => RedisDeliveryPolicy.Attempt(0).Should().Be(1));
        MSTestAssertions.That(() => RedisDeliveryPolicy.Attempt(1).Should().Be(1));
        MSTestAssertions.That(() => RedisDeliveryPolicy.Attempt(2).Should().Be(2));
        MSTestAssertions.That(() => RedisDeliveryPolicy.Decide(1, 3, true).Should().Be(RedisDeliveryAction.Retry));
        MSTestAssertions.That(() => RedisDeliveryPolicy.Decide(3, 3, true).Should().Be(RedisDeliveryAction.DeadLetter));
        MSTestAssertions.That(() => RedisDeliveryPolicy.Decide(4, 3, true).Should().Be(RedisDeliveryAction.DeadLetter));
        MSTestAssertions.That(() => RedisDeliveryPolicy.Decide(3, 3, false).Should().Be(RedisDeliveryAction.Retry));
    }

    [TestMethod]
    public void Wire_RoundTripsTheEnvelope() {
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
        var fields = RedisTransportWire.CreateFields(envelope);
        var entry = new StreamEntry("1-0", fields);
        var roundTripped = RedisTransportWire.ReadEnvelope(entry, "subject");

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
    public void DeadLetterFields_PreserveTheEnvelopeAndAddDiagnostics() {
        // Arrange
        var envelope = new TransportEnvelope(
            "message-1",
            "Contract.Type",
            "application/json",
            new byte[] { 1, 2, 3 },
            null,
            null,
            null,
            null,
            DateTimeOffset.UtcNow,
            new Dictionary<string, string>(StringComparer.Ordinal),
            new TransportTopology("subject", "subject", "subject", "subject"),
            TransportDeliveryMode.Publish);

        // Act
        var fields = RedisTransportWire.CreateDeadLetterFields(
            envelope,
            "subject",
            "1-0",
            3,
            new InvalidOperationException("boom"));
        var entry = new StreamEntry("2-0", fields);

        // Assert
        MSTestAssertions.That(() => entry["header:" + RedisTransportWire.DeadLetterHeader].ToString().Should().Be("true"));
        MSTestAssertions.That(() => entry["header:" + RedisTransportWire.DeadLetterOriginalStreamHeader].ToString().Should().Be("subject"));
        MSTestAssertions.That(() => entry["header:" + RedisTransportWire.DeadLetterOriginalIdHeader].ToString().Should().Be("1-0"));
        MSTestAssertions.That(() => entry["header:" + RedisTransportWire.DeliveryAttemptsHeader].ToString().Should().Be("3"));
        MSTestAssertions.That(() => entry["header:" + RedisTransportWire.DeadLetterReasonHeader].ToString().Should().Contain("boom"));
    }

    [TestMethod]
    public void RawDeadLetterFields_PreserveUndecodableValues() {
        // Arrange
        var entry = new StreamEntry("1-0", [new NameValueEntry("payload", "not-json")]);

        // Act
        var fields = RedisTransportWire.CreateRawDeadLetterFields(
            entry,
            "subject",
            2,
            new FormatException("bad entry"));
        var deadLetter = new StreamEntry("2-0", fields);

        // Assert
        MSTestAssertions.That(() => deadLetter[RedisTransportWire.PayloadField].ToString().Should().Be("not-json"));
        MSTestAssertions.That(() => deadLetter["header:" + RedisTransportWire.DeadLetterHeader].ToString().Should().Be("true"));
        MSTestAssertions.That(() => deadLetter["header:" + RedisTransportWire.DeliveryAttemptsHeader].ToString().Should().Be("2"));
    }

    [TestMethod]
    public void InvalidConnectionString_IsRejectedWhenTheTransportIsConstructed() {
        // Arrange
        var options = new RedisTransportOptions { ConnectionString = "localhost:99999" };

        // Act
        var thrown = Capture(() => _ = new RedisTransport(
            Options.Create(options),
            CreateSerializer(),
            [],
            new TransportNamingConvention()));

        // Assert
        MSTestAssertions.That(() => thrown.Should().BeOfType<ArgumentException>());
    }

    [TestMethod]
    public void InvalidReadCount_IsRejectedWhenTheTransportIsConstructed() {
        // Arrange
        var options = new RedisTransportOptions { ReadCount = 0 };

        // Act
        var thrown = Capture(() => _ = new RedisTransport(
            Options.Create(options),
            CreateSerializer(),
            [],
            new TransportNamingConvention()));

        // Assert
        MSTestAssertions.That(() => thrown.Should().BeOfType<ArgumentOutOfRangeException>());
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
}
