//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//
namespace Jeninnet.CQRS.Transport.Grpc.Extensions;

/// <summary>Registration for the gRPC client transport and server service.</summary>
public static class ServiceCollectionExtensions {
    /// <summary>
    /// Adds the gRPC client transport, selects <see cref="CqrsTransportMode.External"/>, and wires
    /// the hosted service that starts and stops the channel with the host.
    /// </summary>
    /// <remarks>
    /// Add at least one <see cref="IMessageTransportHandler"/> and one subscription to begin
    /// consuming. User registrations made before this call win (<c>TryAdd</c>). The server must
    /// register <c>AddCqrsGrpcServer()</c> and map <c>MapCqrsGrpc()</c>.
    /// </remarks>
    /// <param name="services">The <see cref="IServiceCollection"/> to add to.</param>
    /// <param name="configure">Optional configuration of <see cref="GrpcTransportOptions"/>.</param>
    /// <returns>The updated <see cref="IServiceCollection"/> instance.</returns>
    public static IServiceCollection AddCqrsGrpcClient(
        this IServiceCollection services,
        Action<GrpcTransportOptions>? configure = null) {
        Guard.NotNull(services);

        services.AddCqrsMessageSerialization();
        services.AddCqrsReceivePipeline();
        services.AddCqrsObservers();
        services.AddOptions<GrpcTransportOptions>();
        services.AddOptions<CqrsTransportOptions>();
        services.Configure<CqrsTransportOptions>(static options => options.Mode = CqrsTransportMode.External);
        services.TryAddSingleton(new TransportNamingConvention());

        if(configure is not null) {
            services.Configure(configure);
        }

        services.TryAddSingleton<IMessageTransport, GrpcTransport>();
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IHostedService, GrpcTransportHostedService>());

        return services;
    }

    /// <summary>
    /// Adds the gRPC server service and subscriber registry. Map the service with
    /// <c>MapCqrsGrpc()</c>.
    /// </summary>
    /// <param name="services">The <see cref="IServiceCollection"/> to add to.</param>
    /// <param name="configure">Optional configuration of the ASP.NET Core gRPC service options.</param>
    /// <returns>The updated <see cref="IServiceCollection"/> instance.</returns>
    public static IServiceCollection AddCqrsGrpcServer(
        this IServiceCollection services,
        Action<GrpcServiceOptions>? configure = null) {
        Guard.NotNull(services);

        services.AddGrpc(options => configure?.Invoke(options));
        services.TryAddSingleton<GrpcSubscriptionRegistry>();
        services.TryAddTransient<CqrsGrpcService>();

        return services;
    }
}

/// <summary>Starts and stops the registered gRPC transport with the host lifetime.</summary>
internal sealed class GrpcTransportHostedService(IMessageTransport transport) : IHostedService {
    private readonly IMessageTransport _transport = transport ?? throw new ArgumentNullException(nameof(transport));

    /// <inheritdoc />
    public Task StartAsync(CancellationToken cancellationToken) =>
        _transport.StartAsync(cancellationToken);

    /// <inheritdoc />
    public Task StopAsync(CancellationToken cancellationToken) =>
        _transport.StopAsync(cancellationToken);
}
