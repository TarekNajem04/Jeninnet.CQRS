//
// Copyright (c) Jeninnet.
// Licensed under the MIT License.
//

using Jeninnet.CQRS.Interfaces;
using Jeninnet.CQRS.Sagas;

namespace Company.Namespace;

public enum FeatureNameEvent { Started = 0 }

public sealed record FeatureNameStarted(string Id) : INotification;

public sealed class FeatureNameSaga : SagaStateMachine<FeatureNameSagaState, FeatureNameEvent> {
    protected override void Configure() {
        Initially("Completed");
        Correlate<FeatureNameStarted>(FeatureNameEvent.Started, static message => message.Id)
            .Initially()
            .TransitionTo("Completed")
            .Completed();
    }
}
