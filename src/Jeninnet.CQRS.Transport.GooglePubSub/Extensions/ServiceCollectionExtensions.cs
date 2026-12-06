//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//
namespace Jeninnet.CQRS.Transport.GooglePubSub.Extensions;

/// <summary>Registration for the Google Cloud Pub/Sub transport.</summary>
public static class ServiceCollectionExtensions {
    /// <summary>
    /// Adds the Google Cloud Pub/Sub transport, selects <see cref="CqrsTransportMode.External"/>,
    /// and wires the hosted service that starts and stops the clients with the host.
    /// </summary>
    /// <remarks>
    /// Add at least one <see cref="IMessageTransportHandler"/> and one subscription to begin
    /// consuming. User registrations made before this call win (<c>TryAdd</c>). The transport
    /// creates one topic and one subscription per handler by default.
    /// </remarks>
    /// <param name="services">The <see cref="IServiceCollection"/> to add to.</param>
    /// <param name="configure">Optional configuration of <see cref="GooglePubSubTransportOptions"/>.</param>
    /// <returns>The updated <see cref="IServiceCollection"/> instance.</returns>
    public static IServiceCollection AddCqrsGooglePubSub(
        this IServiceCollection services,
        Action<GooglePubSubTransportOptions>? configure = null) {
        Guard.NotNull(services);

        services.AddCqrsMessageSerialization();
        services.AddCqrsReceivePipeline();
        services.AddCqrsObservers();
        services.AddOptions<GooglePubSubTransportOptions>();
        services.AddOptions<CqrsTransportOptions>();
        services.Configure<CqrsTransportOptions>(static options => options.Mode = CqrsTransportMode.External);
        services.TryAddSingleton(new TransportNamingConvention());

        if(configure is not null) {
            services.Configure(configure);
        }

        services.TryAddSingleton<IMessageTransport, GooglePubSubTransport>();
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IHostedService, GooglePubSubTransportHostedService>());

        return services;
    }
}

/// <summary>Starts and stops the registered Google Pub/Sub transport with the host lifetime.</summary>
internal sealed class GooglePubSubTransportHostedService(IMessageTransport transport) : IHostedService {
    private readonly IMessageTransport _transport = transport ?? throw new ArgumentNullException(nameof(transport));

    /// <inheritdoc />
    public Task StartAsync(CancellationToken cancellationToken) =>
        _transport.StartAsync(cancellationToken);

    /// <inheritdoc />
    public Task StopAsync(CancellationToken cancellationToken) =>
        _transport.StopAsync(cancellationToken);
}
