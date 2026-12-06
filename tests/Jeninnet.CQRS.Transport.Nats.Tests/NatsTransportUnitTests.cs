//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//
namespace Jeninnet.CQRS.Transport.Nats.Tests;

/// <summary>
/// Broker-free NATS tests: naming, redelivery policy, options validation, and DI registration.
/// These run without Docker; the container-backed suite is <see cref="NatsTransportTests"/>.
/// </summary>
[TestClass]
public sealed class NatsTransportUnitTests {
    [TestMethod]
    public void Topology_ProducesSafeStreamAndConsumerNames() {
        // Act
        var stream = NatsTransportTopology.StreamName("cqrs.Orders.OrderPlaced");
        var consumer = NatsTransportTopology.ConsumerName("cqrs.Orders.OrderPlaced", typeof(string), 2);
        var deadLetter = NatsTransportTopology.DeadLetterSubject("cqrs.Orders.OrderPlaced", ".dlq");

        // Assert
        MSTestAssertions.That(() => stream.Should().Be("cqrs_Orders_OrderPlaced"));
        MSTestAssertions.That(() => consumer.Should().Be("cqrs_Orders_OrderPlaced-String-handler-2"));
        MSTestAssertions.That(() => deadLetter.Should().Be("cqrs.Orders.OrderPlaced.dlq"));
    }

    [TestMethod]
    public void DeliveryPolicy_RedeliversUntilTheLimit_ThenDeadLetters() {
        // Assert
        MSTestAssertions.That(() => NatsDeliveryPolicy.Decide(1, 3, true).Should().Be(NatsDeliveryAction.Nak));
        MSTestAssertions.That(() => NatsDeliveryPolicy.Decide(3, 3, true).Should().Be(NatsDeliveryAction.DeadLetter));
        MSTestAssertions.That(() => NatsDeliveryPolicy.Decide(4, 3, true).Should().Be(NatsDeliveryAction.DeadLetter));
        MSTestAssertions.That(() => NatsDeliveryPolicy.Decide(3, 3, false).Should().Be(NatsDeliveryAction.Nak));
    }

    [TestMethod]
    public void InvalidUrl_IsRejectedWhenTheTransportIsConstructed() {
        // Arrange
        var options = new NatsTransportOptions { Url = "not-a-nats-url" };

        // Act
        var thrown = Capture(() => _ = new NatsTransport(
            Options.Create(options),
            CreateSerializer(),
            [],
            new TransportNamingConvention()));

        // Assert
        MSTestAssertions.That(() => thrown.Should().BeOfType<ArgumentException>());
    }

    [TestMethod]
    public void InvalidPrefetch_IsRejectedWhenTheTransportIsConstructed() {
        // Arrange
        var options = new NatsTransportOptions { PrefetchCount = 0 };

        // Act
        var thrown = Capture(() => _ = new NatsTransport(
            Options.Create(options),
            CreateSerializer(),
            [],
            new TransportNamingConvention()));

        // Assert
        MSTestAssertions.That(() => thrown.Should().BeOfType<ArgumentOutOfRangeException>());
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
