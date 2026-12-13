//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//

namespace Jeninnet.CQRS.Cli;

/// <summary>Parsed command-line options.</summary>
public sealed record CliOptions(
    string Command,
    IReadOnlyList<string> Arguments,
    string? AssemblyPath,
    bool Json,
    bool Explain,
    bool All,
    bool Confirm,
    bool DryRun,
    IReadOnlyDictionary<string, string> Values,
    TimeSpan Timeout);

/// <summary>Thrown for invalid command-line usage.</summary>
public sealed class CliUsageException(string message) : Exception(message);

/// <summary>Small dependency-free command-line parser for the CLI.</summary>
public static class CommandLine {
    /// <summary>Parses process arguments.</summary>
    public static CliOptions Parse(IReadOnlyList<string> args) {
        ArgumentNullException.ThrowIfNull(args);

        if(args.Count == 0) {
            return new CliOptions("help", [], null, false, false, false, false, true, new Dictionary<string, string>(0), TimeSpan.FromSeconds(30));
        }

        var command = args[0];
        var arguments = new List<string>();
        string? assembly = null;
        var json = false;
        var explain = false;
        var all = false;
        var confirm = false;
        var dryRun = true;
        var dryRunRequested = false;
        var values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var timeout = TimeSpan.FromSeconds(30);

        var index = 1;
        while(index < args.Count) {
            var arg = args[index++];
            switch(arg) {
                case "--json":
                    json = true;
                    break;
                case "--explain":
                    explain = true;
                    break;
                case "--all":
                    all = true;
                    break;
                case "--confirm":
                    confirm = true;
                    dryRun = false;
                    break;
                case "--dry-run":
                    dryRun = true;
                    dryRunRequested = true;
                    values["dry-run"] = "true";
                    break;
                case "--force":
                    values["force"] = "true";
                    break;
                case "--allow-remote":
                    values["allow-remote"] = "true";
                    break;
                case "--tenant":
                case "--type":
                case "--status":
                case "--limit":
                case "--actor":
                case "--due":
                case "--id":
                case "--state-type":
                case "--older-than":
                case "--newer-than":
                case "--key":
                case "--batch-size":
                case "--name":
                case "--namespace":
                case "--output":
                case "--project":
                case "--url":
                case "--baseline":
                case "--format":
                case "--title":
                case "--api-version":
                case "--prefix":
                    values[arg[2..]] = RequireValue(args, ref index, arg);
                    break;
                case "--assembly":
                    assembly = RequireValue(args, ref index, "--assembly");
                    break;
                case "--timeout":
                    timeout = ParseTimeout(RequireValue(args, ref index, "--timeout"));
                    break;
                case "--help":
                case "-h":
                    return new CliOptions("help", [], assembly, json, explain, all, confirm, dryRun, values, timeout);
                default:
                    if(arg.StartsWith("--", StringComparison.Ordinal)) {
                        throw new CliUsageException($"Unknown option '{arg}'.");
                    }

                    arguments.Add(arg);
                    break;
            }
        }

        if(confirm && dryRunRequested) {
            throw new CliUsageException("--confirm and --dry-run are mutually exclusive.");
        }

        return new CliOptions(command, arguments, assembly, json, explain, all, confirm, dryRun, values, timeout);
    }

    private static string RequireValue(IReadOnlyList<string> args, ref int index, string option) {
        if(index >= args.Count) {
            throw new CliUsageException($"{option} requires a value.");
        }

        return args[index++];
    }

    private static TimeSpan ParseTimeout(string value) {
        if(!int.TryParse(value, out var seconds) || seconds <= 0) {
            throw new CliUsageException("--timeout requires a positive number of seconds.");
        }

        return TimeSpan.FromSeconds(seconds);
    }
}
