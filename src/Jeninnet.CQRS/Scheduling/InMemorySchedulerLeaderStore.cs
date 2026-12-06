//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//
namespace Jeninnet.CQRS.Scheduling;

/// <summary>
/// Process-local <see cref="ISchedulerLeaderStore"/>. Use it for a single host, tests, and local
/// development. Multiple hosts need the EF Core store so they share one leader row.
/// </summary>
public sealed class InMemorySchedulerLeaderStore : ISchedulerLeaderStore {
    private readonly Lock _sync = new();
    private readonly Dictionary<string, SchedulerLeaderLease> _leases = new(StringComparer.Ordinal);

    /// <inheritdoc />
    public Task<SchedulerLeaderLease?> TryAcquireAsync(
        string scope,
        string owner,
        DateTimeOffset now,
        TimeSpan leaseDuration,
        CancellationToken cancellationToken = default) {
        Validate(scope, owner);

        if(leaseDuration <= TimeSpan.Zero) {
            throw new ArgumentOutOfRangeException(nameof(leaseDuration), leaseDuration, "Lease duration must be greater than zero.");
        }

        cancellationToken.ThrowIfCancellationRequested();
        lock(_sync) {
            if(_leases.TryGetValue(scope, out var current) &&
               !string.Equals(current.Owner, owner, StringComparison.Ordinal) &&
               current.ExpiresAtUtc > now) {
                return Task.FromResult<SchedulerLeaderLease?>(null);
            }

            var lease = new SchedulerLeaderLease(scope, owner, now, now + leaseDuration);
            _leases[scope] = lease;

            return Task.FromResult<SchedulerLeaderLease?>(lease);
        }
    }

    /// <inheritdoc />
    public Task ReleaseAsync(string scope, string owner, CancellationToken cancellationToken = default) {
        Validate(scope, owner);
        cancellationToken.ThrowIfCancellationRequested();

        lock(_sync) {
            if(_leases.TryGetValue(scope, out var current) &&
               string.Equals(current.Owner, owner, StringComparison.Ordinal)) {
                _leases.Remove(scope);
            }
        }

        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public Task<SchedulerLeaderLease?> GetAsync(string scope, CancellationToken cancellationToken = default) {
        Guard.NotNullOrWhiteSpace(scope);
        cancellationToken.ThrowIfCancellationRequested();

        lock(_sync) {
            return Task.FromResult(_leases.TryGetValue(scope, out var current)
                ? current
                : null);
        }
    }

    private static void Validate(string scope, string owner) {
        Guard.NotNullOrWhiteSpace(scope);
        Guard.NotNullOrWhiteSpace(owner);
    }
}
