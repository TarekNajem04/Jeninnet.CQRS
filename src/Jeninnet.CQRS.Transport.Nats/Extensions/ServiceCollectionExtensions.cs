//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//
namespace Jeninnet.CQRS.Transport.Nats.Extensions;

/// <summary>Registration for the NATS JetStream transport.</summary>
public static class ServiceCollectionExtensions {
    /// <summary>
    /// Adds the NATS JetStream transport, selects <see cref="CqrsTransportMode.External"/>, and
    /// wires the hosted service that starts and stops the connection with the host.
    /// </summary>
    /// <remarks>
    /// Add at least one <see cref="IMessageTransportHandler"/> and one subscription to begin
    /// consuming. User registrations made before this call win (<c>TryAdd</c>). The transport
    /// creates durable streams and consumers by default; set
    /// <see cref="NatsTransportOptions.CreateStreams"/> to false only when the topology is managed
    /// externally.
    /// </remarks>
    /// <param name="services">The <see cref="IServiceCollection"/> to add to.</param>
    /// <param name="configure">Optional configuration of <see cref="NatsTransportOptions"/>.</param>
    /// <returns>The updated <see cref="IServiceCollection"/> instance.</returns>
    public static IServiceCollection AddCqrsNats(
        this IServiceCollection services,
        Action<NatsTransportOptions>? configure = null) {
        Guard.NotNull(services);

        services.AddCqrsMessageSerialization();
        services.AddCqrsReceivePipeline();
        services.AddCqrsObservers();
        services.AddOptions<NatsTransportOptions>();
        services.AddOptions<CqrsTransportOptions>();
        services.Configure<CqrsTransportOptions>(static options => options.Mode = CqrsTransportMode.External);
        services.TryAddSingleton(new TransportNamingConvention());

        if(configure is not null) {
            services.Configure(configure);
        }

        services.TryAddSingleton<IMessageTransport, NatsTransport>();
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IHostedService, NatsTransportHostedService>());

        return services;
    }
}

/// <summary>Starts and stops the registered transport with the host lifetime.</summary>
internal sealed class NatsTransportHostedService(IMessageTransport transport) : IHostedService {
    private readonly IMessageTransport _transport = transport ?? throw new ArgumentNullException(nameof(transport));

    /// <inheritdoc />
    public Task StartAsync(CancellationToken cancellationToken) =>
        _transport.StartAsync(cancellationToken);

    /// <inheritdoc />
    public Task StopAsync(CancellationToken cancellationToken) =>
        _transport.StopAsync(cancellationToken);
}
