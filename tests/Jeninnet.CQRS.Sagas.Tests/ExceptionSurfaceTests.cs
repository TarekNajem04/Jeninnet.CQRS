//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//

namespace Jeninnet.CQRS.Sagas.Tests;

[TestClass]
public sealed class ExceptionSurfaceTests {
    [TestMethod]
    public void RoutingSlipConcurrency_Default_Reports_No_Details() {
        var exception = new RoutingSlipConcurrencyException();

        MSTestAssertions.That(() => exception.SlipId.Should().BeEmpty());
        MSTestAssertions.That(() => exception.ExpectedVersion.Should().Be(-1));
        MSTestAssertions.That(() => exception.ActualVersion.Should().Be(-1));
    }

    [TestMethod]
    public void RoutingSlipConcurrency_Full_Reports_Version_Race() {
        var inner = new InvalidOperationException("provider");
        var exception = new RoutingSlipConcurrencyException("slip-1", 2, 3, inner);

        MSTestAssertions.That(() => exception.SlipId.Should().Be("slip-1"));
        MSTestAssertions.That(() => exception.ExpectedVersion.Should().Be(2));
        MSTestAssertions.That(() => exception.ActualVersion.Should().Be(3));
        MSTestAssertions.That(() => exception.InnerException.Should().BeSameAs(inner));
        MSTestAssertions.That(() => exception.Message.Should().Contain("expected version 2"));
    }

    [TestMethod]
    public void RoutingSlipStepFailed_Reports_Persisted_Fields() {
        var exception = new RoutingSlipStepFailedException("slip-2", "reserve", "TimeoutException", "timed out");

        MSTestAssertions.That(() => exception.SlipId.Should().Be("slip-2"));
        MSTestAssertions.That(() => exception.StepName.Should().Be("reserve"));
        MSTestAssertions.That(() => exception.OriginalErrorType.Should().Be("TimeoutException"));
        MSTestAssertions.That(() => exception.OriginalErrorMessage.Should().Be("timed out"));
        MSTestAssertions.That(() => exception.Message.Should().Contain("timed out"));
    }

    [TestMethod]
    public void RoutingSlipCompensation_Reports_Both_Failures() {
        var execution = new InvalidOperationException("execution failed");
        var compensation = new InvalidOperationException("compensation failed");
        var exception = new RoutingSlipCompensationException("slip-3", "reserve", execution, "release", compensation);

        MSTestAssertions.That(() => exception.SlipId.Should().Be("slip-3"));
        MSTestAssertions.That(() => exception.FailedStep.Should().Be("reserve"));
        MSTestAssertions.That(() => exception.ExecutionError.Should().BeSameAs(execution));
        MSTestAssertions.That(() => exception.CompensationStep.Should().Be("release"));
        MSTestAssertions.That(() => exception.CompensationError.Should().BeSameAs(compensation));
        MSTestAssertions.That(() => exception.InnerException.Should().BeOfType<AggregateException>());
        MSTestAssertions.That(() => exception.Message.Should().Contain("compensation 'release'"));
    }

    [TestMethod]
    public void SagaConcurrency_Reports_Version_Race() {
        var exception = new SagaConcurrencyException("saga-1", typeof(string), 4, 5);

        MSTestAssertions.That(() => exception.SagaId.Should().Be("saga-1"));
        MSTestAssertions.That(() => exception.StateType.Should().Be(typeof(string)));
        MSTestAssertions.That(() => exception.ExpectedVersion.Should().Be(4));
        MSTestAssertions.That(() => exception.ActualVersion.Should().Be(5));
        MSTestAssertions.That(() => exception.Message.Should().Contain("expected version 4"));
    }

    [TestMethod]
    public void SagaCorrelation_Reports_Message_Type() {
        var exception = new SagaCorrelationException(typeof(OrderSubmitted));

        MSTestAssertions.That(() => exception.MessageType.Should().Be(typeof(OrderSubmitted)));
        MSTestAssertions.That(() => exception.Message.Should().Contain(nameof(OrderSubmitted)));
    }

    private sealed record OrderSubmitted(string OrderId) : INotification;
}
