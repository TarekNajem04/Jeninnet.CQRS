//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//
namespace Jeninnet.CQRS.Sagas.Tests;

/// <summary>Declaration and validation rules for saga operator actions.</summary>
[TestClass]
public sealed class SagaOperationalActionTests {
    [TestMethod]
    public void DeclaredActions_AreListedInDeclarationOrder() {
        var catalog = new SagaAdminCatalog([new DeclaredActionsSaga()]);

        var actions = catalog.GetActions(nameof(OperationalState));

        MSTestAssertions.That(() => actions.Select(static action => action.Name).Should().Equal("retry", "terminate", "compensate"));
        MSTestAssertions.That(() => actions.Select(static action => action.Kind).Should().Equal(
            SagaOperationalActionKind.Retry,
            SagaOperationalActionKind.Terminate,
            SagaOperationalActionKind.Compensate));
        MSTestAssertions.That(() => actions[0].AllowedState.Should().Be("Active"));
        MSTestAssertions.That(() => actions[1].TargetState.Should().Be("Faulted"));
    }

    [TestMethod]
    public void UnknownAllowedState_IsRejectedAtConfiguration() {
        var error = CaptureConfigurationError(new UnknownAllowedStateSaga());

        MSTestAssertions.That(() => error.Message.Should().Contain("unknown state 'Missing'"));
    }

    [TestMethod]
    public void DuplicateActionName_IsRejectedAtConfiguration() {
        var error = CaptureConfigurationError(new DuplicateActionSaga());

        MSTestAssertions.That(() => error.Message.Should().Contain("more than once"));
    }

    [TestMethod]
    public void NonTerminalTarget_IsRejectedAtConfiguration() {
        var error = CaptureConfigurationError(new NonTerminalTargetSaga());

        MSTestAssertions.That(() => error.Message.Should().Contain("declared terminal state"));
    }

    [TestMethod]
    public void CompensateWithoutDeclaredSteps_IsRejectedAtConfiguration() {
        var error = CaptureConfigurationError(new CompensateWithoutStepsSaga());

        MSTestAssertions.That(() => error.Message.Should().Contain("declares no compensation steps"));
    }

    private static InvalidOperationException CaptureConfigurationError(ISaga machine) {
        try {
            _ = new SagaAdminCatalog([machine]).GetActions(machine.StateType.Name);
        }
        catch(InvalidOperationException exception) {
            return exception;
        }

        throw new InvalidOperationException("Expected the saga action declaration to be rejected.");
    }

    public sealed class OperationalState : ISagaState {
        public string CurrentState { get; set; } = string.Empty;
        public string Id { get; set; } = string.Empty;
    }

    public sealed record OperationalStarted(string Id) : INotification;
    public sealed record OperationalFailed(string Id) : INotification;
    public sealed record OperationalRetry(string Id) : ICommand;
    public sealed record OperationalUndo(string Id) : ICommand;

    public sealed class DeclaredActionsSaga : SagaStateMachine<OperationalState, OperationalEvent> {
        protected override void Configure() {
            Initially("Active");

            Correlate<OperationalStarted>(OperationalEvent.Started, static message => message.Id)
                .Initially()
                .Then(static (state, message) => state.Id = message.Id)
                .TransitionTo("Active")
                .Compensate("undo", static state => new OperationalUndo(state.Id));

            Correlate<OperationalFailed>(OperationalEvent.Failed, static message => message.Id)
                .InState("Active")
                .Failure()
                .TransitionTo("Faulted");

            RetryAction("retry", static state => new OperationalRetry(state.Id), allowedState: "Active");
            TerminateAction("terminate", "Faulted");
            CompensateAction("compensate", "Faulted");
        }
    }

    public sealed class UnknownAllowedStateSaga : SagaStateMachine<OperationalState, OperationalEvent> {
        protected override void Configure() {
            Initially("Active");
            RetryAction("retry", static state => new OperationalRetry(state.Id), allowedState: "Missing");
        }
    }

    public sealed class DuplicateActionSaga : SagaStateMachine<OperationalState, OperationalEvent> {
        protected override void Configure() {
            Initially("Active");
            RetryAction("retry", static state => new OperationalRetry(state.Id));
            RetryAction("retry", static state => new OperationalRetry(state.Id));
        }
    }

    public sealed class NonTerminalTargetSaga : SagaStateMachine<OperationalState, OperationalEvent> {
        protected override void Configure() {
            Initially("Active");
            TerminateAction("terminate", "Active");
        }
    }

    public sealed class CompensateWithoutStepsSaga : SagaStateMachine<OperationalState, OperationalEvent> {
        protected override void Configure() {
            Initially("Active");

            Correlate<OperationalFailed>(OperationalEvent.Failed, static message => message.Id)
                .InState("Active")
                .Failure()
                .TransitionTo("Faulted");

            CompensateAction("compensate", "Faulted");
        }
    }

    public enum OperationalEvent {
        Started = 0,
        Failed = 1,
    }
}
