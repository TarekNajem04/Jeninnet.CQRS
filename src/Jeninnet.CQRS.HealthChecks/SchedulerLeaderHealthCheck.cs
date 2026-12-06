//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//
namespace Jeninnet.CQRS.HealthChecks;

/// <summary>
/// Reports the scheduler leadership lease. Disabled leader election is healthy, a missing leader is
/// degraded, an expired lease is unhealthy, and a lease that has not renewed within
/// <see cref="SchedulerHealthOptions.LeaderStaleAfter"/> is degraded.
/// </summary>
public sealed class SchedulerLeaderHealthCheck : IHealthCheck {
    private readonly ISchedulerLeaderStore _store;
    private readonly TimeProvider _clock;
    private readonly string _scope;
    private readonly bool _enabled;
    private readonly TimeSpan _staleAfter;

    /// <summary>Initializes the check.</summary>
    /// <param name="store">The leadership store. Never <see langword="null"/>.</param>
    /// <param name="schedulerOptions">The scheduler options that name the leadership scope.</param>
    /// <param name="healthOptions">The staleness threshold.</param>
    /// <param name="clock">The clock used for lease age.</param>
    public SchedulerLeaderHealthCheck(
        ISchedulerLeaderStore store,
        IOptions<SchedulerOptions> schedulerOptions,
        IOptions<SchedulerHealthOptions> healthOptions,
        TimeProvider clock) {
        _store = store ?? throw new ArgumentNullException(nameof(store));
        _clock = clock ?? throw new ArgumentNullException(nameof(clock));

        var scheduler = (schedulerOptions ?? throw new ArgumentNullException(nameof(schedulerOptions))).Value;
        _enabled = scheduler.LeaderElectionEnabled;
        _scope = StringCompat.IsNullOrWhiteSpace(scheduler.LeaderScope) ? "default" : scheduler.LeaderScope;
        _staleAfter = (healthOptions ?? throw new ArgumentNullException(nameof(healthOptions))).Value.LeaderStaleAfter;

        if(_staleAfter <= TimeSpan.Zero) {
            throw new ArgumentOutOfRangeException(
                nameof(healthOptions),
                _staleAfter,
                "SchedulerHealthOptions.LeaderStaleAfter must be greater than zero.");
        }
    }

    /// <inheritdoc />
    public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default) {
        var data = new Dictionary<string, object> {
            ["enabled"] = _enabled,
            ["scope"] = _scope,
            ["staleAfterSeconds"] = _staleAfter.TotalSeconds,
        };

        if(!_enabled) {
            return HealthCheckResult.Healthy("Scheduler leader election is disabled.", data);
        }

        SchedulerLeaderLease? lease;
        try {
            lease = await _store.GetAsync(_scope, cancellationToken).ConfigureAwait(false);
        }
        catch(OperationCanceledException) when(cancellationToken.IsCancellationRequested) {
            throw;
        }
        catch(Exception exception) {
            return HealthCheckResult.Unhealthy("Failed to read the scheduler leader.", exception, data);
        }

        if(lease is null) {
            return HealthCheckResult.Degraded("No scheduler leader is recorded.", data: data);
        }

        var now = _clock.GetUtcNow();
        var age = now - lease.RenewedAtUtc;
        age = age < TimeSpan.Zero ? TimeSpan.Zero : age;

        data["owner"] = lease.Owner;
        data["renewedAtUtc"] = lease.RenewedAtUtc;
        data["expiresAtUtc"] = lease.ExpiresAtUtc;
        data["ageSeconds"] = age.TotalSeconds;

        if(lease.ExpiresAtUtc <= now) {
            return HealthCheckResult.Unhealthy(
                $"Scheduler leader lease expired {age.TotalSeconds:F0}s after the last renewal.",
                data: data);
        }

        if(age >= _staleAfter) {
            return HealthCheckResult.Degraded(
                $"Scheduler leader has not renewed for {age.TotalSeconds:F0}s (threshold {_staleAfter.TotalSeconds:F0}s).",
                data: data);
        }

        return HealthCheckResult.Healthy($"Scheduler leader '{lease.Owner}' renewed {age.TotalSeconds:F0}s ago.", data);
    }
}
