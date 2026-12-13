//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//

namespace Jeninnet.CQRS.Administration;

/// <summary>Filters shared by the durable-store admin operations.</summary>
public sealed record AdminMessageFilter {
    /// <summary>Gets or initializes the tenant id filter.</summary>
    public string? TenantId { get; init; }

    /// <summary>Gets or initializes the message type filter (simple or full name).</summary>
    public string? MessageType { get; init; }

    /// <summary>Gets or initializes the status filter.</summary>
    public string? Status { get; init; }

    /// <summary>Gets or initializes the correlation id filter.</summary>
    public string? CorrelationId { get; init; }

    /// <summary>Gets or initializes the oldest timestamp (inclusive).</summary>
    public DateTimeOffset? NewerThanUtc { get; init; }

    /// <summary>Gets or initializes the newest timestamp (inclusive).</summary>
    public DateTimeOffset? OlderThanUtc { get; init; }

    /// <summary>Gets or initializes the maximum number of rows to return. Default is 100.</summary>
    public int Limit { get; init; } = 100;

    /// <summary>Gets or initializes the number of rows to skip.</summary>
    public int Offset { get; init; }
}

/// <summary>One row shown by an admin list operation.</summary>
public sealed record AdminMessageSummary(
    string Key,
    string Store,
    string MessageType,
    string? TenantId,
    string Status,
    DateTimeOffset? TimestampUtc,
    int Attempts = 0,
    string? ErrorType = null,
    string? ErrorMessage = null,
    string? PayloadPreview = null,
    IReadOnlyDictionary<string, string>? Headers = null);

/// <summary>Full details for a single admin row. Headers are redacted before they leave the store.</summary>
public sealed record AdminMessageDetails(
    AdminMessageSummary Summary,
    string? Payload,
    IReadOnlyDictionary<string, string>? Headers = null);

/// <summary>Options for a purge operation. Dry run is the default.</summary>
public sealed record AdminPurgeOptions {
    /// <summary>Gets or initializes whether the purge only counts matching rows. Default is true.</summary>
    public bool DryRun { get; init; } = true;

    /// <summary>Gets or initializes whether destructive execution is explicitly confirmed.</summary>
    public bool Confirm { get; init; }

    /// <summary>Gets or initializes the maximum rows removed in one call. Default is 500.</summary>
    public int BatchSize { get; init; } = 500;
}

/// <summary>The result of a purge request.</summary>
public sealed record AdminPurgeResult(int Matched, int Removed, bool DryRun);

/// <summary>The result of a replay request.</summary>
public sealed record AdminReplayResult(string Key, bool Found, bool Replayed, string? Error = null);

/// <summary>The result of a cancel, reschedule, or terminal-mark request.</summary>
public sealed record AdminOperationResult(string Key, bool Success, string? Error = null);

/// <summary>Audit record written for destructive or replay operations.</summary>
public sealed record AdminAuditRecord(
    DateTimeOffset TimestampUtc,
    string Actor,
    string Store,
    string Operation,
    AdminMessageFilter Filter,
    int Matched,
    int Affected,
    bool DryRun,
    bool Success,
    string? Error = null) {
    /// <summary>
    /// Gets the single target key or saga identity for a targeted operation, or
    /// <see langword="null"/> for a filter-based operation such as purge. It never contains a
    /// payload, headers, or secrets.
    /// </summary>
    public string? Target { get; init; }
}

/// <summary>Writes admin audit records. Implementations must not throw into the operation.</summary>
public interface IAdminAuditSink {
    /// <summary>Writes one audit record.</summary>
    Task WriteAsync(AdminAuditRecord record, CancellationToken cancellationToken = default);
}

/// <summary>Process-local audit sink useful for tests and CLI runs without durable audit storage.</summary>
public sealed class InMemoryAdminAuditSink : IAdminAuditSink {
    private readonly object _gate = new(); // NOSONAR: System.Threading.Lock is unavailable on netstandard2.0/net462; the object lock is the compatible shim.
    private readonly List<AdminAuditRecord> _records = [];

    /// <summary>Gets the recorded audit entries.</summary>
    public IReadOnlyList<AdminAuditRecord> Records {
        get {
            lock(_gate) {
                return _records.ToArray();
            }
        }
    }

    /// <inheritdoc />
    public Task WriteAsync(AdminAuditRecord record, CancellationToken cancellationToken = default) {
        Guard.NotNull(record);
        lock(_gate) {
            _records.Add(record);
        }

        return Task.CompletedTask;
    }
}

/// <summary>Redacts sensitive header values before admin output.</summary>
public static class AdminHeaderRedaction {
    private static readonly string[] _sensitiveFragments = [
        "authorization",
        "cookie",
        "token",
        "secret",
        "password",
        "api-key",
        "apikey",
        "x-api-key",
        "credential",
        "connectionstring",
    ];

    /// <summary>Returns a copy with sensitive values replaced by <c>***</c>.</summary>
    public static IReadOnlyDictionary<string, string> Redact(IReadOnlyDictionary<string, string>? headers) {
        if(headers is null || headers.Count == 0) {
            return new Dictionary<string, string>(0);
        }

        var redacted = new Dictionary<string, string>(headers.Count, StringComparer.OrdinalIgnoreCase);
        foreach(var pair in headers) {
            redacted[pair.Key] = IsSensitive(pair.Key) ? "***" : pair.Value;
        }

        return redacted;
    }

    /// <summary>Returns whether a header name is sensitive.</summary>
    [System.Diagnostics.CodeAnalysis.SuppressMessage(
        "Performance",
        "CA2249:Consider using String.Contains instead of String.IndexOf",
        Justification = "netstandard2.0 does not expose Contains(string, StringComparison).")]
    public static bool IsSensitive(string name) {
        Guard.NotNull(name);

        return _sensitiveFragments.Any(fragment =>
            name.IndexOf(fragment, StringComparison.OrdinalIgnoreCase) >= 0);
    }
}
