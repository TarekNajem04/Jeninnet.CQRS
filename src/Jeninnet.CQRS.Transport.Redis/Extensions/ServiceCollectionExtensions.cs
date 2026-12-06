//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//
namespace Jeninnet.CQRS.Transport.Redis.Extensions;

/// <summary>Registration for the Redis Streams transport.</summary>
public static class ServiceCollectionExtensions {
    /// <summary>
    /// Adds the Redis Streams transport, selects <see cref="CqrsTransportMode.External"/>, and
    /// wires the hosted service that starts and stops the multiplexer with the host.
    /// </summary>
    /// <remarks>
    /// Add at least one <see cref="IMessageTransportHandler"/> and one subscription to begin
    /// consuming. User registrations made before this call win (<c>TryAdd</c>). The transport
    /// creates one consumer group per handler, starting at new entries.
    /// </remarks>
    /// <param name="services">The <see cref="IServiceCollection"/> to add to.</param>
    /// <param name="configure">Optional configuration of <see cref="RedisTransportOptions"/>.</param>
    /// <returns>The updated <see cref="IServiceCollection"/> instance.</returns>
    public static IServiceCollection AddCqrsRedis(
        this IServiceCollection services,
        Action<RedisTransportOptions>? configure = null) {
        Guard.NotNull(services);

        services.AddCqrsMessageSerialization();
        services.AddCqrsReceivePipeline();
        services.AddCqrsObservers();
        services.AddOptions<RedisTransportOptions>();
        services.AddOptions<CqrsTransportOptions>();
        services.Configure<CqrsTransportOptions>(static options => options.Mode = CqrsTransportMode.External);
        services.TryAddSingleton(new TransportNamingConvention());

        if(configure is not null) {
            services.Configure(configure);
        }

        services.TryAddSingleton<IMessageTransport, RedisTransport>();
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IHostedService, RedisTransportHostedService>());

        return services;
    }
}

/// <summary>Starts and stops the registered Redis transport with the host lifetime.</summary>
internal sealed class RedisTransportHostedService(IMessageTransport transport) : IHostedService {
    private readonly IMessageTransport _transport = transport ?? throw new ArgumentNullException(nameof(transport));

    /// <inheritdoc />
    public Task StartAsync(CancellationToken cancellationToken) =>
        _transport.StartAsync(cancellationToken);

    /// <inheritdoc />
    public Task StopAsync(CancellationToken cancellationToken) =>
        _transport.StopAsync(cancellationToken);
}
