//
// Copyright (c) Jeninnet.
// Licensed under the MIT License.
//

using Jeninnet.CQRS.Interfaces;

namespace Company.Namespace;

public sealed class FeatureNameQueryHandler : IQueryHandler<FeatureNameQuery, string> {
    public Task<string> HandleAsync(FeatureNameQuery query, CancellationToken cancellationToken) => Task.FromResult(query.Value);
}
