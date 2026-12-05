//
// Copyright (c) Jeninnet.
// Licensed under the MIT License.
//

using Jeninnet.CQRS.AspNetCore;
using Jeninnet.CQRS.Interfaces;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Routing;

namespace Company.Namespace;

public sealed record FeatureNameRequest(string Value) : ICommand<string>;

public static class FeatureNameEndpoint {
    public static RouteHandlerBuilder MapFeatureName(this IEndpointRouteBuilder endpoints, string pattern = "/api/feature-name") =>
        endpoints.MapCqrsCommand<FeatureNameRequest, string>(pattern, "POST");
}
