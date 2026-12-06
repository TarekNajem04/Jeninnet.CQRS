//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//
namespace Jeninnet.CQRS.Transport.GooglePubSub.Tests;

/// <summary>Broker-free Pub/Sub tests: topology, wire mapping, options, and DI.</summary>
[TestClass]
public sealed class GooglePubSubTransportUnitTests {
    [TestMethod]
    public void Topology_ProducesPubSubSafeIds() {
        // Act
        var topic = GooglePubSubTopology.TopicId("cqrs.Orders.Order Placed");
        var subscription = GooglePubSubTopology.SubscriptionId(topic, 2);
        var deadLetter = GooglePubSubTopology.DeadLetterTopicId(topic, "-dlq");

        // Assert
        MSTestAssertions.That(() => topic.Should().Be("cqrs.Orders.Order-Placed"));
        MSTestAssertions.That(() => subscription.Should().Be("cqrs.Orders.Order-Placed-sub-2"));
        MSTestAssertions.That(() => deadLetter.Should().Be("cqrs.Orders.Order-Placed-dlq"));
    }

    [TestMethod]
    public void Topology_PrefixesInvalidTopicStarts() {
        // Act
        var topic = GooglePubSubTopology.TopicId("123 invalid topic");

        // Assert
        MSTestAssertions.That(() => topic.Should().Be("cqrs-123-invalid-topic"));
    }

    [TestMethod]
    public void Wire_RoundTripsTheEnvelope() {
        // Arrange
        var timestamp = new DateTimeOffset(2026, 12, 6, 10, 0, 0, TimeSpan.Zero);
        var headers = new Dictionary<string, string>(StringComparer.Ordinal) { ["trace"] = "abc" };
        TransportHeaders.SetMetadata(headers, "Contract.Type", 3, "application/json");
        headers[TransportEnvelopeHeaders.MessageId] = "message-1";
        headers[TransportEnvelopeHeaders.CorrelationId] = "correlation-1";
        headers[TransportEnvelopeHeaders.CausationId] = "causation-1";
        headers[TransportEnvelopeHeaders.PartitionKey] = "partition-1";
        headers[TransportEnvelopeHeaders.DeliveryMode] = "publish";
        headers[TransportHeaders.Tenant] = "tenant-1";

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
            headers,
            new TransportTopology("subject", "subject", "subject", "subject"),
            TransportDeliveryMode.Publish) {
            MessageVersion = 3,
        };

        // Act
        var message = GooglePubSubWire.CreateMessage(envelope, enableOrdering: true);
        var published = new PubsubMessage(message) {
            MessageId = "pubsub-1",
            PublishTime = Google.Protobuf.WellKnownTypes.Timestamp.FromDateTimeOffset(timestamp),
        };
        var roundTripped = GooglePubSubWire.ReadEnvelope(published, "subject", 2);

        // Assert
        MSTestAssertions.That(() => message.OrderingKey.Should().Be("partition-1"));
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
        MSTestAssertions.That(() => roundTripped.Headers["x-cqrs-delivery-attempts"].Should().Be("2"));
        MSTestAssertions.That(() => roundTripped.Topology.Topic.Should().Be("subject"));
        MSTestAssertions.That(() => roundTripped.DeliveryMode.Should().Be(TransportDeliveryMode.Publish));
        MSTestAssertions.That(() => roundTripped.MessageVersion.Should().Be(3));
    }

    [TestMethod]
    public void Wire_LeavesOrderingKeyEmptyWhenOrderingIsDisabled() {
        // Arrange
        var envelope = new TransportEnvelope(
            "message-1",
            "Contract.Type",
            "application/json",
            ReadOnlyMemory<byte>.Empty,
            null,
            null,
            null,
            "partition-1",
            DateTimeOffset.UtcNow,
            new Dictionary<string, string>(StringComparer.Ordinal),
            new TransportTopology("subject", "subject", "subject", "subject"),
            TransportDeliveryMode.Send);

        // Act
        var message = GooglePubSubWire.CreateMessage(envelope, enableOrdering: false);

        // Assert
        MSTestAssertions.That(() => message.OrderingKey.Should().BeEmpty());
    }

    [TestMethod]
    public void MissingProjectId_IsRejectedWhenTheTransportIsConstructed() {
        // Arrange
        var options = new GooglePubSubTransportOptions { ProjectId = "" };

        // Act
        var thrown = Capture(() => _ = new GooglePubSubTransport(
            Options.Create(options),
            CreateSerializer(),
            [],
            new TransportNamingConvention()));

        // Assert
        MSTestAssertions.That(() => thrown.Should().BeOfType<ArgumentException>());
    }

    [TestMethod]
    public void InvalidDeliveryAttempts_IsRejectedWhenTheTransportIsConstructed() {
        // Arrange
        var options = new GooglePubSubTransportOptions { ProjectId = "project", MaxDeliveryAttempts = 4 };

        // Act
        var thrown = Capture(() => _ = new GooglePubSubTransport(
            Options.Create(options),
            CreateSerializer(),
            [],
            new TransportNamingConvention()));

        // Assert
        MSTestAssertions.That(() => thrown.Should().BeOfType<ArgumentOutOfRangeException>());
    }

    [TestMethod]
    public void EmulatorAndCredentials_AreRejectedTogether() {
        // Arrange
        var options = new GooglePubSubTransportOptions {
            ProjectId = "project",
            EmulatorHost = "localhost:8085",
            CredentialsPath = "credentials.json",
        };

        // Act
        var thrown = Capture(() => _ = new GooglePubSubTransport(
            Options.Create(options),
            CreateSerializer(),
            [],
            new TransportNamingConvention()));

        // Assert
        MSTestAssertions.That(() => thrown.Should().BeOfType<ArgumentException>());
    }

    [TestMethod]
    public void AddCqrsGooglePubSub_RegistersTheTransportAndSelectsExternalMode() {
        // Arrange
        var services = new ServiceCollection();

        // Act
        services.AddCqrsGooglePubSub(static options => {
            options.ProjectId = "project";
            options.Subscriptions.Add(new GooglePubSubSubscription { MessageType = typeof(TransportContractMessage) });
        });
        using var provider = services.BuildServiceProvider();
        var transport = provider.GetRequiredService<IMessageTransport>();
        var mode = provider.GetRequiredService<IOptions<CqrsTransportOptions>>().Value.Mode;
        var hostedServices = provider.GetServices<Microsoft.Extensions.Hosting.IHostedService>().ToList();

        // Assert
        MSTestAssertions.That(() => transport.Should().BeOfType<GooglePubSubTransport>());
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
