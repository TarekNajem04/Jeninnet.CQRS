//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//
namespace Jeninnet.CQRS.Extensions;

/// <summary>
/// Extension methods for registering transports.
/// </summary>
public static partial class ServiceCollectionExtensions {
    /// <summary>
    /// Registers the in-memory transport used by tests and local development. It serializes
    /// through the configured <see cref="IMessageSerializer"/> and delivers envelopes to every
    /// registered <see cref="IMessageTransportHandler"/>; no broker is involved.
    /// </summary>
    /// <remarks>
    /// This selects <see cref="CqrsTransportMode.InMemory"/> in <see cref="CqrsTransportOptions"/>.
    /// Without this call the default remains <see cref="CqrsTransportMode.InProcess"/>, which keeps
    /// the existing in-process relay and outbox behavior. User registrations of
    /// <see cref="IMessageTransport"/>, <see cref="TransportNamingConvention"/>, or
    /// <see cref="IMessageSerializer"/> made before this call win.
    /// </remarks>
    /// <param name="services">The <see cref="IServiceCollection"/> to add to.</param>
    /// <returns>The updated <see cref="IServiceCollection"/> instance.</returns>
    public static IServiceCollection AddCqrsInMemoryTransport(this IServiceCollection services) {
        Guard.NotNull(services);

        services.AddCqrsMessageSerialization();
        services.AddCqrsReceivePipeline();
        services.AddCqrsObservers();
        services.TryAddSingleton(TimeProvider.System);
        services.AddOptions<CqrsTransportOptions>();
        services.Configure<CqrsTransportOptions>(static options => options.Mode = CqrsTransportMode.InMemory);
        services.TryAddSingleton(new TransportNamingConvention());
        services.TryAddSingleton<IMessageTransport, InMemoryTransport>();

        return services;
    }

    /// <summary>
    /// Registers a batch consumer and exposes it to the transport's single-message consumer list
    /// through a <see cref="BatchTransportHandler"/> adapter.
    /// </summary>
    /// <remarks>
    /// A transport that supports batching (the in-memory transport and Kafka) reads
    /// <see cref="IMessageBatchTransportHandler.BatchOptions"/> and delivers bounded batches. Other
    /// transports call the adapter one envelope at a time, so the handler still receives a
    /// one-envelope batch and no second registration path is needed. Register the transport after
    /// this call; the adapter is an <see cref="IMessageTransportHandler"/> like any other consumer.
    /// </remarks>
    /// <typeparam name="TBatchHandler">The batch consumer implementation.</typeparam>
    /// <param name="services">The <see cref="IServiceCollection"/> to add to.</param>
    /// <returns>The updated <see cref="IServiceCollection"/> instance.</returns>
    public static IServiceCollection AddCqrsBatchConsumer<TBatchHandler>(this IServiceCollection services)
        where TBatchHandler : class, IMessageBatchTransportHandler {
        Guard.NotNull(services);

        services.TryAddSingleton<TBatchHandler>();
        services.AddSingleton<IMessageTransportHandler>(static provider =>
            new BatchTransportHandler(provider.GetRequiredService<TBatchHandler>()));

        return services;
    }
}
