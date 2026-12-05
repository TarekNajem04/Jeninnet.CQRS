//
// Copyright (c) Jeninnet.
// Licensed under the MIT License.
//

using Jeninnet.CQRS.Interfaces;

namespace Company.Namespace;

public sealed class FeatureNameCommandHandler : ICommandHandler<FeatureNameCommand, string> {
    public Task<string> HandleAsync(FeatureNameCommand command, CancellationToken cancellationToken) => Task.FromResult(command.Value);
}
