//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//

namespace Jeninnet.CQRS.Cli;

/// <summary>Durable-store admin commands.</summary>
public static class AdminCommands {
    private static readonly JsonSerializerOptions _json = new() {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };
    private const string OutboxKind = "outbox";
    private const string DeadLetterKind = "dead-letter";
    private const string DeferredKind = "deferred";

    /// <summary>Runs an outbox, dead-letter, deferred, or saga command.</summary>
    public static int Run(CliOptions options, TextWriter output, TextWriter error) {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(output);
        ArgumentNullException.ThrowIfNull(error);

        if(string.IsNullOrWhiteSpace(options.AssemblyPath)) {
            throw new CliUsageException("--assembly <path> is required for admin commands.");
        }

        var inspection = AssemblyInspector.Inspect(options.AssemblyPath);
        var provider = ApplicationAdminStores.TryLoad(inspection, out var providerError);
        if(provider is null) {
            error.WriteLine(providerError ?? "No public ICqrsAdminStoreProvider with a parameterless constructor was found in the assembly.");
            return 1;
        }

        if(options.Arguments.Count == 0) {
            throw new CliUsageException($"{options.Command} requires a subcommand: list, show, replay, purge, cancel, reschedule, or mark-terminal.");
        }

        var operation = options.Arguments[0].ToLowerInvariant();
        return options.Command.ToLowerInvariant() switch {
            OutboxKind => RunOutbox(options, operation, provider.Outbox, output, error),
            DeadLetterKind or "deadletter" => RunDeadLetter(options, operation, provider.DeadLetters, output, error),
            DeferredKind => RunDeferred(options, operation, provider.Deferred, output, error),
            "saga" => RunSaga(options, operation, provider.Sagas, output, error),
            _ => throw new CliUsageException($"Unknown admin command '{options.Command}'."),
        };
    }

    private static int RunOutbox(CliOptions options, string operation, IOutboxAdminStore? store, TextWriter output, TextWriter error) {
        if(store is null) {
            error.WriteLine("The outbox admin store is not registered by the application provider.");
            return 1;
        }

        return operation switch {
            "list" => List(options, store.ListAsync, OutboxKind, output),
            "show" => Show(options, store.GetAsync, OutboxKind, output),
            "replay" => Replay(options, store.ReplayAsync, OutboxKind, output),
            "purge" => Purge(options, store.PurgeAsync, OutboxKind, output),
            _ => throw new CliUsageException("outbox supports list, show, replay, or purge."),
        };
    }

    private static int RunDeadLetter(CliOptions options, string operation, IDeadLetterAdminStore? store, TextWriter output, TextWriter error) {
        if(store is null) {
            error.WriteLine("The dead-letter admin store is not registered by the application provider.");
            return 1;
        }

        return operation switch {
            "list" => List(options, store.ListAsync, DeadLetterKind, output),
            "show" => Show(options, store.GetAsync, DeadLetterKind, output),
            "replay" => Replay(options, store.ReplayAsync, DeadLetterKind, output),
            "purge" => Purge(options, store.PurgeAsync, DeadLetterKind, output),
            _ => throw new CliUsageException("dead-letter supports list, show, replay, or purge."),
        };
    }

    private static int RunDeferred(CliOptions options, string operation, IDeferredAdminStore? store, TextWriter output, TextWriter error) {
        if(store is null) {
            error.WriteLine("The deferred admin store is not registered by the application provider.");
            return 1;
        }

        return operation switch {
            "list" => List(options, store.ListAsync, DeferredKind, output),
            "show" => Show(options, store.GetAsync, DeferredKind, output),
            "cancel" => Cancel(options, store, output),
            "reschedule" => Reschedule(options, store, output),
            _ => throw new CliUsageException("deferred supports list, show, cancel, or reschedule."),
        };
    }

    private static int RunSaga(CliOptions options, string operation, ISagaAdminStore? store, TextWriter output, TextWriter error) {
        if(store is null) {
            error.WriteLine("The saga admin store is not registered by the application provider.");
            return 1;
        }

        return operation switch {
            "list" => List(options, store.ListAsync, "saga", output),
            "show" => ShowSaga(options, store, output),
            "mark-terminal" => MarkTerminal(options, store, output),
            _ => throw new CliUsageException("saga supports list, show, or mark-terminal."),
        };
    }

    private static int List(CliOptions options, Func<AdminMessageFilter, CancellationToken, Task<IReadOnlyList<AdminMessageSummary>>> list, string store, TextWriter output) {
        var filter = BuildFilter(options);
        var rows = list(filter, CancellationToken.None).GetAwaiter().GetResult();
        if(options.Json) {
            WriteJson(output, new { command = store, operation = "list", filter, rows });
        } else {
            output.WriteLine($"{store}: {rows.Count} row(s)");
            foreach(var row in rows) {
                output.WriteLine($"  {row.Key} | {row.MessageType} | {row.Status} | {row.TenantId ?? "-"} | {row.TimestampUtc:O}".TrimEnd());
            }
        }

        return 0;
    }

    private static int Show(CliOptions options, Func<string, CancellationToken, Task<AdminMessageDetails?>> get, string store, TextWriter output) {
        var key = Key(options);
        var details = get(key, CancellationToken.None).GetAwaiter().GetResult();
        if(details is null) {
            output.WriteLine($"{store}: '{key}' not found");
            return 1;
        }

        if(options.Json) {
            WriteJson(output, new { command = store, operation = "show", details, headers = AdminHeaderRedaction.Redact(details.Headers) });
        } else {
            WriteSummary(output, details.Summary);
            output.WriteLine($"payload: {details.Payload}");
            foreach(var header in AdminHeaderRedaction.Redact(details.Headers)) {
                output.WriteLine($"header: {header.Key} = {header.Value}");
            }
        }

        return 0;
    }

    private static int Replay(CliOptions options, Func<string, string, CancellationToken, Task<AdminReplayResult>> replay, string store, TextWriter output) {
        var key = Key(options);
        var result = replay(Actor(options), key, CancellationToken.None).GetAwaiter().GetResult();
        WriteResult(output, options.Json, store, "replay", result);
        return result.Replayed ? 0 : 1;
    }

    private static int Purge(CliOptions options, Func<string, AdminMessageFilter, AdminPurgeOptions, CancellationToken, Task<AdminPurgeResult>> purge, string store, TextWriter output) {
        var filter = BuildFilter(options);
        var purgeOptions = new AdminPurgeOptions {
            DryRun = options.DryRun,
            Confirm = options.Confirm,
            BatchSize = ParseInt(options, "batch-size", 500),
        };
        var result = purge(Actor(options), filter, purgeOptions, CancellationToken.None).GetAwaiter().GetResult();
        if(options.Json) {
            WriteJson(output, new { command = store, operation = "purge", filter, options = purgeOptions, result });
        } else {
            output.WriteLine($"{store}: matched {result.Matched}, removed {result.Removed}, dry-run {result.DryRun}");
            if(result.DryRun) {
                output.WriteLine("No changes were made. Re-run with --confirm to execute the purge.");
            }
        }

        return 0;
    }

    private static int Cancel(CliOptions options, IDeferredAdminStore store, TextWriter output) {
        var key = Key(options);
        var result = store.CancelAsync(Actor(options), key, CancellationToken.None).GetAwaiter().GetResult();
        WriteResult(output, options.Json, DeferredKind, "cancel", result);
        return result.Success ? 0 : 1;
    }

    private static int Reschedule(CliOptions options, IDeferredAdminStore store, TextWriter output) {
        var key = Key(options);
        var due = ParseDue(options);
        var result = store.RescheduleAsync(Actor(options), key, due, CancellationToken.None).GetAwaiter().GetResult();
        WriteResult(output, options.Json, DeferredKind, "reschedule", result);
        return result.Success ? 0 : 1;
    }

    private static int ShowSaga(CliOptions options, ISagaAdminStore store, TextWriter output) {
        var (stateType, sagaId) = SagaIdentity(options);
        var details = store.GetAsync(stateType, sagaId, CancellationToken.None).GetAwaiter().GetResult();
        if(details is null) {
            output.WriteLine($"saga: '{sagaId}' not found");
            return 1;
        }

        if(options.Json) {
            WriteJson(output, new { command = "saga", operation = "show", details, headers = AdminHeaderRedaction.Redact(details.Headers) });
        } else {
            WriteSummary(output, details.Summary);
            output.WriteLine($"payload: {details.Payload}");
        }

        return 0;
    }

    private static int MarkTerminal(CliOptions options, ISagaAdminStore store, TextWriter output) {
        var (stateType, sagaId) = SagaIdentity(options);
        var result = store.MarkTerminalAsync(Actor(options), stateType, sagaId, CancellationToken.None).GetAwaiter().GetResult();
        WriteResult(output, options.Json, "saga", "mark-terminal", result);
        return result.Success ? 0 : 1;
    }

    private static AdminMessageFilter BuildFilter(CliOptions options) => new() {
        TenantId = Value(options, "tenant"),
        MessageType = Value(options, "type"),
        Status = Value(options, "status"),
        OlderThanUtc = ParseDate(options, "older-than"),
        NewerThanUtc = ParseDate(options, "newer-than"),
        Limit = ParseInt(options, "limit", 100),
    };

    private static string Key(CliOptions options) {
        var key = options.Arguments.Count > 1 ? options.Arguments[1] : Value(options, "key");
        return string.IsNullOrWhiteSpace(key) ? throw new CliUsageException("A key is required.") : key;
    }

    private static (string StateType, string SagaId) SagaIdentity(CliOptions options) {
        var stateType = Value(options, "state-type");
        var id = Value(options, "id");

        if(string.IsNullOrWhiteSpace(stateType) && options.Arguments.Count > 1) {
            stateType = options.Arguments[1];
        }

        if(string.IsNullOrWhiteSpace(id) && options.Arguments.Count > 2) {
            id = options.Arguments[2];
        }

        return string.IsNullOrWhiteSpace(stateType) || string.IsNullOrWhiteSpace(id)
            ? throw new CliUsageException("Saga commands require --state-type and --id (or type and id arguments).")
            : (stateType, id);
    }

    private static string Actor(CliOptions options) => Value(options, "actor") ?? Environment.UserName;

    private static string? Value(CliOptions options, string name) =>
        options.Values.TryGetValue(name, out var value) ? value : null;

    private static int ParseInt(CliOptions options, string name, int fallback) {
        var value = Value(options, name);
        if(string.IsNullOrWhiteSpace(value)) {
            return fallback;
        }

        return int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed) && parsed > 0
            ? parsed
            : throw new CliUsageException($"--{name} requires a positive number.");
    }

    private static DateTimeOffset? ParseDate(CliOptions options, string name) {
        var value = Value(options, name);
        if(string.IsNullOrWhiteSpace(value)) {
            return null;
        }

        return DateTimeOffset.TryParse(value, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var parsed)
            ? parsed
            : throw new CliUsageException($"--{name} requires an ISO-8601 timestamp.");
    }

    private static DateTimeOffset ParseDue(CliOptions options) {
        var value = Value(options, "due");
        if(string.IsNullOrWhiteSpace(value)) {
            throw new CliUsageException("--due is required for reschedule.");
        }

        return DateTimeOffset.TryParse(value, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var parsed)
            ? parsed
            : throw new CliUsageException("--due requires an ISO-8601 timestamp.");
    }

    private static void WriteSummary(TextWriter output, AdminMessageSummary summary) {
        output.WriteLine($"{summary.Store}: {summary.Key}");
        output.WriteLine($"  type: {summary.MessageType}");
        output.WriteLine($"  status: {summary.Status}");
        output.WriteLine($"  tenant: {summary.TenantId ?? "-"}");
        output.WriteLine($"  timestamp: {summary.TimestampUtc:O}");
        if(summary.ErrorMessage is not null) {
            output.WriteLine($"  error: {summary.ErrorType}: {summary.ErrorMessage}");
        }
    }

    private static void WriteResult(TextWriter output, bool json, string store, string operation, object result) {
        if(json) {
            WriteJson(output, new { command = store, operation, result });
        } else {
            output.WriteLine($"{store} {operation}: {result}");
        }
    }

    private static void WriteJson(TextWriter output, object value) {
        var node = JsonSerializer.SerializeToNode(value, _json)?.AsObject();
        if(node is not null) {
            node["schemaVersion"] = 1;
        }

        output.WriteLine(node?.ToJsonString(_json) ?? "{}");
    }
}
