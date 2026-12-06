//
// Copyright (c) Jeninnet.
// Licensed under the MIT License.
//

using Jeninnet.CQRS.AspNetCore;
using Jeninnet.CQRS.Interfaces;

namespace Company.Namespace;

public sealed record FeatureNameRequest(string Value) : ICommand<string>;

[CqrsEndpoint(
    typeof(FeatureNameRequest),
    "POST",
    "/api/feature-name",
    Name = "FeatureName",
    Tag = "FeatureName")]
public static partial class FeatureNameEndpoint {
}
