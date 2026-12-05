//
// Copyright (c) Jeninnet.
// Licensed under the MIT License.
//

using Jeninnet.CQRS.Sagas;

namespace Company.Namespace;

public sealed class FeatureNameSagaState : ISagaState {
    public string CurrentState { get; set; } = string.Empty;
}
