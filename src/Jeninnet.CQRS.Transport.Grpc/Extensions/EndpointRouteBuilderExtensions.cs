//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//
namespace Jeninnet.CQRS.Transport.Grpc.Extensions;

/// <summary>Endpoint mapping for the gRPC transport service.</summary>
public static class EndpointRouteBuilderExtensions {
    /// <summary>Maps the CQRS transport gRPC service.</summary>
    /// <param name="endpoints">The endpoint route builder.</param>
    /// <returns>The gRPC endpoint convention builder.</returns>
    public static GrpcServiceEndpointConventionBuilder MapCqrsGrpc(this IEndpointRouteBuilder endpoints) {
        Guard.NotNull(endpoints);

        return endpoints.MapGrpcService<CqrsGrpcService>();
    }
}
