//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//

namespace Jeninnet.CQRS.Idempotency.EntityFrameworkCore.Administration;

/// <summary>Registers EF Core admin stores for outbox, dead-letter, and deferred rows.</summary>
public static class AdminServiceCollectionExtensions {
    /// <summary>Registers the admin stores over the shared idempotency database.</summary>
    /// <param name="services">The service collection.</param>
    /// <param name="configureDb">Registers the context factory when given.</param>
    /// <returns>The updated service collection.</returns>
    public static IServiceCollection AddCqrsEfAdministration(
        this IServiceCollection services,
        Action<DbContextOptionsBuilder>? configureDb = null) {
        ArgumentNullException.ThrowIfNull(services);

        if(configureDb is not null) {
            services.AddDbContextFactory<IdempotencyDbContext>(configureDb);
        }

        services.TryAddSingleton(TimeProvider.System);
        services.TryAddSingleton<IAdminAuditSink, InMemoryAdminAuditSink>();
        services.TryAddSingleton<IOutboxAdminStore, EfOutboxAdminStore>();
        services.TryAddSingleton<IDeadLetterAdminStore, EfDeadLetterAdminStore>();
        services.TryAddSingleton<IDeferredAdminStore, EfDeferredAdminStore>();
        services.Replace(ServiceDescriptor.Singleton<IInboxAdminStore, EfInboxAdminStore>());
        services.Replace(ServiceDescriptor.Singleton<ISchedulerAdminStore, EfSchedulerAdminStore>());
        services.Replace(ServiceDescriptor.Singleton<IJobAdminStore, EfJobAdminStore>());

        return services;
    }
}
