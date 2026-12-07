//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//
using Jeninnet.CQRS.DeadLetters;
using Jeninnet.CQRS.Extensions;
using Jeninnet.CQRS.Transports;

namespace Jeninnet.CQRS.Transport.SqlServer.Extensions;

/// <summary>Registration for the SQL Server transport.</summary>
public static class ServiceCollectionExtensions {
    /// <summary>
    /// Adds the SQL Server transport, selects <see cref="CqrsTransportMode.External"/>, and wires
    /// the hosted service that starts/stops the receive loops with the host.
    /// </summary>
    /// <remarks>
    /// The application owns the queue table and its migration. Set
    /// <see cref="SqlServerTransportOptions.EnsureSchema"/> only for local development or tests.
    /// Add at least one <see cref="IMessageTransportHandler"/>; each handler polls its own queue
    /// name, while publish fans out one row per handler. The core dead-letter store is registered.
    /// </remarks>
    /// <param name="services">The <see cref="IServiceCollection"/> to add to.</param>
    /// <param name="configure">Optional configuration of <see cref="SqlServerTransportOptions"/>.</param>
    /// <returns>The updated <see cref="IServiceCollection"/> instance.</returns>
    public static IServiceCollection AddCqrsSqlServer(
        this IServiceCollection services,
        Action<SqlServerTransportOptions>? configure = null) {
        Guard.NotNull(services);

        services.AddCqrsMessageSerialization();
        services.AddCqrsReceivePipeline();
        services.AddCqrsObservers();
        services.AddCqrsDeadLetters();
        services.AddOptions<SqlServerTransportOptions>();
        services.AddOptions<CqrsTransportOptions>();
        services.Configure<CqrsTransportOptions>(static options => options.Mode = CqrsTransportMode.External);
        services.TryAddSingleton(new TransportNamingConvention());

        if(configure is not null) {
            services.Configure(configure);
        }

        services.TryAddSingleton<IMessageTransport, SqlServerTransport>();
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IHostedService, SqlServerTransportHostedService>());

        return services;
    }
}

/// <summary>Starts and stops the registered transport with the host lifetime.</summary>
internal sealed class SqlServerTransportHostedService(IMessageTransport transport) : IHostedService {
    private readonly IMessageTransport _transport = transport ?? throw new ArgumentNullException(nameof(transport));

    public Task StartAsync(CancellationToken cancellationToken) =>
        _transport.StartAsync(cancellationToken);

    public Task StopAsync(CancellationToken cancellationToken) =>
        _transport.StopAsync(cancellationToken);
}
