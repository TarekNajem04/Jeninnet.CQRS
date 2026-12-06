//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//

namespace Jeninnet.CQRS.Sagas.Extensions;

/// <summary>Registration for the optional saga timeline.</summary>
public static class SagaTimelineServiceCollectionExtensions {
    /// <summary>
    /// Adds the in-memory saga timeline and the observer that records transitions, compensation
    /// steps, and faults. Register the saga machines with <c>AddCqrsSagas</c>; call this after or
    /// before that registration. For restart-safe history, use
    /// <c>AddCqrsEfSagaTimeline()</c> from the EF Core package instead.
    /// </summary>
    /// <param name="services">The service collection.</param>
    /// <param name="configure">Optional configuration of <see cref="SagaTimelineOptions"/>.</param>
    /// <returns>The updated service collection.</returns>
    public static IServiceCollection AddCqrsSagaTimeline(this IServiceCollection services, Action<SagaTimelineOptions>? configure = null) {
        Guard.NotNull(services);

        services.AddOptions<SagaTimelineOptions>();
        if(configure is not null) {
            services.Configure(configure);
        }

        services.TryAddSingleton(TimeProvider.System);
        services.TryAddSingleton<ISagaTimelineStore, InMemorySagaTimelineStore>();
        services.AddCqrsSagaObserver<SagaTimelineObserver>();

        return services;
    }
}
