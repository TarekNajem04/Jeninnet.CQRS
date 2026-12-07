//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//
using Jeninnet.CQRS.Extensions;
using Jeninnet.CQRS.Transports;

namespace Jeninnet.CQRS.Transport.AzureStorageQueues.Extensions;

/// <summary>Registration for the Azure Storage Queues transport.</summary>
public static class ServiceCollectionExtensions {
    /// <summary>
    /// Adds the Azure Storage Queues transport, selects <see cref="CqrsTransportMode.External"/>,
    /// and wires the hosted service that starts/stops the receive loops with the host.
    /// </summary>
    /// <remarks>
    /// The application owns queue creation and the storage account. Set
    /// <see cref="AzureStorageQueuesTransportOptions.EnsureQueues"/> only for local development or
    /// tests. Add at least one <see cref="IMessageTransportHandler"/>; each handler polls its own
    /// queue, while publish fans out one message per handler. The core dead-letter store is
    /// registered.
    /// </remarks>
    /// <param name="services">The <see cref="IServiceCollection"/> to add to.</param>
    /// <param name="configure">Optional configuration of <see cref="AzureStorageQueuesTransportOptions"/>.</param>
    /// <returns>The updated <see cref="IServiceCollection"/> instance.</returns>
    public static IServiceCollection AddCqrsAzureStorageQueues(
        this IServiceCollection services,
        Action<AzureStorageQueuesTransportOptions>? configure = null) {
        Guard.NotNull(services);

        services.AddCqrsMessageSerialization();
        services.AddCqrsReceivePipeline();
        services.AddCqrsObservers();
        services.AddCqrsDeadLetters();
        services.AddOptions<AzureStorageQueuesTransportOptions>();
        services.AddOptions<CqrsTransportOptions>();
        services.Configure<CqrsTransportOptions>(static options => options.Mode = CqrsTransportMode.External);
        services.TryAddSingleton(new TransportNamingConvention());

        if(configure is not null) {
            services.Configure(configure);
        }

        services.TryAddSingleton<IMessageTransport, AzureStorageQueuesTransport>();
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IHostedService, AzureStorageQueuesTransportHostedService>());

        return services;
    }
}

/// <summary>Starts and stops the registered transport with the host lifetime.</summary>
internal sealed class AzureStorageQueuesTransportHostedService(IMessageTransport transport) : IHostedService {
    private readonly IMessageTransport _transport = transport ?? throw new ArgumentNullException(nameof(transport));

    public Task StartAsync(CancellationToken cancellationToken) =>
        _transport.StartAsync(cancellationToken);

    public Task StopAsync(CancellationToken cancellationToken) =>
        _transport.StopAsync(cancellationToken);
}
