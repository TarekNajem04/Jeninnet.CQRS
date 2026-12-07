//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//
using Jeninnet.CQRS.Administration;

namespace Jeninnet.CQRS.Scheduling;

/// <summary>In-memory scheduler store. Rows live only as long as the process; use the EF store for restart safety.</summary>
/// <param name="tenant">The ambient tenant; scopes caller-supplied schedule keys per tenant.</param>
public sealed class InMemorySchedulerStore(ITenantContext? tenant = null) : ISchedulerStore, ISchedulerAdminStore {
    private readonly Lock _sync = new();
    private readonly Dictionary<string, Entry> _entries = new(StringComparer.Ordinal);
    private readonly ITenantContext? _tenant = tenant;

    /// <inheritdoc />
    public Task<bool> TryAddAsync(ScheduledMessage message, CancellationToken cancellationToken = default) {
        Guard.NotNull(message);

        lock(_sync) {
            var key = ScopedKey(message.Key);

            if(_entries.ContainsKey(key)) {
                return Task.FromResult(false);
            }

            _entries.Add(key, new Entry(message));

            return Task.FromResult(true);
        }
    }

    /// <inheritdoc />
    public Task<IReadOnlyList<SchedulerLease>> LeaseDueAsync(string owner, int batchSize, DateTimeOffset now, TimeSpan leaseDuration, CancellationToken cancellationToken = default) {
        ValidateLease(owner, batchSize, leaseDuration);

        lock(_sync) {
            var leases = new List<SchedulerLease>(Math.Min(batchSize, _entries.Count));
            var expiresAtUtc = now + leaseDuration;
            var current = _tenant?.Current;

            foreach(var pair in _entries // NOSONAR: Explicit loop is clearer and faster than a LINQ pipeline here.
                .Where(pair => StringCompat.IsNullOrEmpty(current) || pair.Value.Message.TenantId == current)
                .OrderBy(static pair => pair.Value.Message.NextRunUtc)
                .ThenBy(static pair => pair.Key, StringComparer.Ordinal)) {
                if(leases.Count >= batchSize) {
                    break;
                }

                var entry = pair.Value;

                if(entry.Message.NextRunUtc > now) {
                    continue;
                }

                if(entry.LeaseOwner is not null && entry.LeaseExpiresAtUtc is { } currentExpiry && currentExpiry > now) {
                    continue;
                }

                var leased = entry.Message with { Version = entry.Message.Version + 1 };
                entry.Message = leased;
                entry.LeaseOwner = owner;
                entry.LeaseExpiresAtUtc = expiresAtUtc;
                leases.Add(new SchedulerLease(leased, owner, expiresAtUtc));
            }

            return Task.FromResult<IReadOnlyList<SchedulerLease>>(leases);
        }
    }

    /// <inheritdoc />
    public Task<bool> CompleteAsync(string key, string owner, long version, CancellationToken cancellationToken = default) {
        ValidateKeyOwner(key, owner);

        lock(_sync) {
            if(!_entries.TryGetValue(ScopedKey(key), out var entry) || !entry.IsOwned(owner, version)) {
                return Task.FromResult(false);
            }

            _entries.Remove(ScopedKey(key));

            return Task.FromResult(true);
        }
    }

    /// <inheritdoc />
    public Task<bool> ScheduleNextAsync(string key, string owner, long version, DateTimeOffset nextRunUtc, CancellationToken cancellationToken = default) {
        ValidateKeyOwner(key, owner);

        lock(_sync) {
            if(!_entries.TryGetValue(ScopedKey(key), out var entry) || !entry.IsOwned(owner, version)) {
                return Task.FromResult(false);
            }

            entry.Message = entry.Message with {
                NextRunUtc = nextRunUtc,
                Attempts = 0,
                Version = version + 1,
            };
            entry.LeaseOwner = null;
            entry.LeaseExpiresAtUtc = null;

            return Task.FromResult(true);
        }
    }

    /// <inheritdoc />
    public Task<bool> FailAsync(string key, string owner, long version, Exception error, int attempts, DateTimeOffset nextRunUtc, CancellationToken cancellationToken = default) {
        ValidateKeyOwner(key, owner);
        Guard.NotNull(error);

        lock(_sync) {
            if(!_entries.TryGetValue(ScopedKey(key), out var entry) || !entry.IsOwned(owner, version)) {
                return Task.FromResult(false);
            }

            entry.Message = entry.Message with {
                NextRunUtc = nextRunUtc,
                Attempts = attempts,
                Version = version + 1,
            };
            entry.LeaseOwner = null;
            entry.LeaseExpiresAtUtc = null;

            return Task.FromResult(true);
        }
    }

    /// <inheritdoc />
    public Task<bool> CancelAsync(string key, CancellationToken cancellationToken = default) {
        Guard.NotNullOrWhiteSpace(key);

        lock(_sync) {
            return Task.FromResult(_entries.Remove(ScopedKey(key)));
        }
    }

    /// <inheritdoc />
    public Task<IReadOnlyList<ScheduledMessage>> ListAsync(CancellationToken cancellationToken = default) {
        lock(_sync) {
            var current = _tenant?.Current;
            var listed = _entries.Values
                .Where(entry => StringCompat.IsNullOrEmpty(current) || entry.Message.TenantId == current)
                .Select(static entry => entry.Message)
                .OrderBy(static message => message.NextRunUtc)
                .ThenBy(static message => message.Key, StringComparer.Ordinal)
                .ToList();

            return Task.FromResult<IReadOnlyList<ScheduledMessage>>(listed);
        }
    }

    /// <inheritdoc />
    public Task<IReadOnlyList<AdminMessageSummary>> ListAsync(AdminMessageFilter filter, CancellationToken cancellationToken = default) {
        Guard.NotNull(filter);
        var now = DateTimeOffset.UtcNow;
        var tenantId = string.IsNullOrWhiteSpace(filter.TenantId) ? _tenant?.Current : filter.TenantId;

        lock(_sync) {
            var rows = _entries.Values
                .Where(entry => MatchesAdminFilter(entry, filter, tenantId, now))
                .OrderBy(static entry => entry.Message.NextRunUtc)
                .ThenBy(static entry => entry.Message.Key, StringComparer.Ordinal)
                .Skip(Math.Max(filter.Offset, 0))
                .Take(Math.Min(Math.Max(filter.Limit, 1), 1000))
                .Select(entry => ToAdminSummary(entry.Message, entry.LeaseOwner, entry.LeaseExpiresAtUtc, now))
                .ToList();

            return Task.FromResult<IReadOnlyList<AdminMessageSummary>>(rows);
        }
    }

    /// <inheritdoc />
    public Task<AdminMessageDetails?> GetAsync(string key, string? tenantId = null, CancellationToken cancellationToken = default) {
        Guard.NotNullOrWhiteSpace(key);
        var now = DateTimeOffset.UtcNow;
        var resolvedTenant = string.IsNullOrWhiteSpace(tenantId) ? _tenant?.Current : tenantId;

        lock(_sync) {
            var entry = _entries.Values.FirstOrDefault(candidate =>
                string.Equals(candidate.Message.Key, key, StringComparison.Ordinal) &&
                (string.IsNullOrEmpty(resolvedTenant) || string.Equals(candidate.Message.TenantId, resolvedTenant, StringComparison.Ordinal)));

            return Task.FromResult(entry is null
                ? null
                : new AdminMessageDetails(
                    ToAdminSummary(entry.Message, entry.LeaseOwner, entry.LeaseExpiresAtUtc, now),
                    Encoding.UTF8.GetString(entry.Message.Payload)));
        }
    }

    /// <inheritdoc />
    public Task<long> CountDueAsync(DateTimeOffset now, CancellationToken cancellationToken = default) {
        lock(_sync) {
            var current = _tenant?.Current;

            return Task.FromResult(_entries.Values.LongCount(entry =>
                (StringCompat.IsNullOrEmpty(current) || entry.Message.TenantId == current) &&
                entry.Message.NextRunUtc <= now));
        }
    }

    private string ScopedKey(string key) =>
        _tenant?.Current is { Length: > 0 } currentTenant ? $"{currentTenant}:{key}" : key;

    private static bool MatchesAdminFilter(Entry entry, AdminMessageFilter filter, string? tenantId, DateTimeOffset now) {
        if(!string.IsNullOrWhiteSpace(tenantId) &&
           !string.Equals(entry.Message.TenantId, tenantId, StringComparison.Ordinal)) {
            return false;
        }

        if(!string.IsNullOrWhiteSpace(filter.MessageType) &&
           entry.Message.MessageType.IndexOf(filter.MessageType, StringComparison.OrdinalIgnoreCase) < 0) {
            return false;
        }

        if(filter.NewerThanUtc is { } newer && entry.Message.NextRunUtc < newer) {
            return false;
        }

        if(filter.OlderThanUtc is { } older && entry.Message.NextRunUtc > older) {
            return false;
        }

        if(string.IsNullOrWhiteSpace(filter.Status)) {
            return true;
        }

        var status = StatusOf(entry, now);

        return status.Equals(filter.Status, StringComparison.OrdinalIgnoreCase);
    }

    private static AdminMessageSummary ToAdminSummary(
        ScheduledMessage message,
        string? leaseOwner,
        DateTimeOffset? leaseExpiresAtUtc,
        DateTimeOffset now) =>
        new(
            message.Key,
            "scheduler",
            SimplifyTypeName(message.MessageType),
            string.IsNullOrEmpty(message.TenantId) ? null : message.TenantId,
            StatusOf(leaseOwner, leaseExpiresAtUtc, message.NextRunUtc, now),
            message.NextRunUtc,
            message.Attempts);

    private static string StatusOf(Entry entry, DateTimeOffset now) =>
        StatusOf(entry.LeaseOwner, entry.LeaseExpiresAtUtc, entry.Message.NextRunUtc, now);

    private static string StatusOf(string? leaseOwner, DateTimeOffset? leaseExpiresAtUtc, DateTimeOffset nextRunUtc, DateTimeOffset now) =>
        leaseOwner is not null && leaseExpiresAtUtc is { } expiry && expiry > now
            ? "leased"
            : nextRunUtc <= now
                ? "due"
                : "scheduled";

    private static string SimplifyTypeName(string typeName) {
        if(string.IsNullOrWhiteSpace(typeName)) {
            return string.Empty;
        }

        var comma = typeName.IndexOf(',');
        var simple = comma >= 0 ? typeName.Substring(0, comma) : typeName;
        var dot = simple.LastIndexOf('.');

        return dot >= 0 ? simple.Substring(dot + 1) : simple;
    }

    private static void ValidateLease(string owner, int batchSize, TimeSpan leaseDuration) {
        Guard.NotNullOrWhiteSpace(owner);

        if(batchSize < 1) {
            throw new ArgumentOutOfRangeException(nameof(batchSize), batchSize, "Batch size must be at least 1.");
        }

        if(leaseDuration <= TimeSpan.Zero) {
            throw new ArgumentOutOfRangeException(nameof(leaseDuration), leaseDuration, "Lease duration must be greater than zero.");
        }
    }

    private static void ValidateKeyOwner(string key, string owner) {
        Guard.NotNullOrWhiteSpace(key);
        Guard.NotNullOrWhiteSpace(owner);
    }

    private sealed class Entry(ScheduledMessage message) {
        internal ScheduledMessage Message { get; set; } = message;

        internal string? LeaseOwner { get; set; }

        internal DateTimeOffset? LeaseExpiresAtUtc { get; set; }

        internal bool IsOwned(string owner, long version) =>
            string.Equals(LeaseOwner, owner, StringComparison.Ordinal) && Message.Version == version;
    }
}
