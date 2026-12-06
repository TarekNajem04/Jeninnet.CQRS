//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//
namespace Jeninnet.CQRS.Sagas.Tests;

/// <summary>State for the timeline compensation saga.</summary>
public sealed class TimelineCompensationState : ISagaState {
    /// <inheritdoc />
    public string CurrentState { get; set; } = string.Empty;

    /// <summary>Gets or sets the correlation id.</summary>
    public string Id { get; set; } = string.Empty;
}

/// <summary>Event identifiers for the timeline compensation saga.</summary>
public enum TimelineCompensationEvent {
    /// <summary>The saga started and recorded two compensable steps.</summary>
    Started = 0,

    /// <summary>A downstream step failed.</summary>
    Failed = 1,
}

/// <summary>Starts the timeline compensation saga.</summary>
/// <param name="Id">The correlation id.</param>
public sealed record TimelineCompensationStarted(string Id) : INotification;

/// <summary>Signals that compensation should run.</summary>
/// <param name="Id">The correlation id.</param>
public sealed record TimelineCompensationFailed(string Id) : INotification;

/// <summary>A compensation command dispatched in reverse step order.</summary>
/// <param name="Name">The step name.</param>
public sealed record TimelineCompensationCommand(string Name) : ICommand;

/// <summary>Two completed steps followed by a failure transition used by the timeline tests.</summary>
public sealed class TimelineCompensationSaga : SagaStateMachine<TimelineCompensationState, TimelineCompensationEvent> {
    /// <inheritdoc />
    protected override void Configure() {
        Initially("Awaiting");

        Correlate<TimelineCompensationStarted>(TimelineCompensationEvent.Started, static message => message.Id)
            .Initially()
            .Then(static (state, message) => state.Id = message.Id)
            .TransitionTo("Awaiting")
            .Compensate("step-1", static _ => new TimelineCompensationCommand("one"))
            .Compensate("step-2", static _ => new TimelineCompensationCommand("two"));

        Correlate<TimelineCompensationFailed>(TimelineCompensationEvent.Failed, static message => message.Id)
            .InState("Awaiting")
            .Failure()
            .TransitionTo("Faulted");
    }
}
