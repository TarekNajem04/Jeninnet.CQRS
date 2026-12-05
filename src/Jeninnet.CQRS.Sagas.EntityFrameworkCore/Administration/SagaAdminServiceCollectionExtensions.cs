//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//

using Jeninnet.CQRS.Administration;

namespace Jeninnet.CQRS.Sagas.EntityFrameworkCore.Administration;

/// <summary>Registers EF Core saga admin operations.</summary>
public static class SagaAdminServiceCollectionExtensions {
    /// <summary>Registers the saga admin store over the saga database.</summary>
    /// <param name="services">The service collection.</param>
    /// <param name="configureDb">Registers the saga context factory when given.</param>
    /// <returns>The updated service collection.</returns>
    public static IServiceCollection AddCqrsEfSagaAdministration(
        this IServiceCollection services,
        Action<DbContextOptionsBuilder>? configureDb = null) {
        ArgumentNullException.ThrowIfNull(services);

        if(configureDb is not null) {
            services.AddDbContextFactory<SagaDbContext>(configureDb);
        }

        services.TryAddSingleton(TimeProvider.System);
        services.TryAddSingleton<IAdminAuditSink, InMemoryAdminAuditSink>();
        services.TryAddSingleton<ISagaAdminStore, EfSagaAdminStore>();

        return services;
    }
}
