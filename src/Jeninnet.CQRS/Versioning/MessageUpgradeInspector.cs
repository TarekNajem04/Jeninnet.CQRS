//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//

namespace Jeninnet.CQRS.Versioning;

/// <summary>One step in an upgrade chain.</summary>
public sealed record MessageUpgradeStep(int FromVersion, int ToVersion, string Upcaster);

/// <summary>Known versions and gaps for one message type.</summary>
public sealed record MessageUpgradePath(
    string MessageType,
    int CurrentVersion,
    IReadOnlyList<MessageUpgradeStep> Steps,
    IReadOnlyList<string> Gaps);

/// <summary>Compatibility report for the registered JSON upcasters.</summary>
public sealed record MessageUpgradeReport(
    IReadOnlyList<MessageUpgradePath> Paths,
    IReadOnlyList<string> Warnings) {
    /// <summary>Gets a value indicating whether every path is contiguous from version 1.</summary>
    public bool IsComplete => Paths.All(static path => path.Gaps.Count == 0) && Warnings.Count == 0;

    /// <summary>Returns a stable, secret-free text block.</summary>
    public string ToText() {
        var lines = new List<string>();
        foreach(var path in Paths) {
            lines.Add($"{path.MessageType}: current={path.CurrentVersion}");
            foreach(var step in path.Steps) {
                lines.Add($"  {step.FromVersion} -> {step.ToVersion} ({step.Upcaster})");
            }

            foreach(var gap in path.Gaps) {
                lines.Add($"  gap: {gap}");
            }
        }

        lines.AddRange(Warnings.Select(static warning => $"warning: {warning}"));
        lines.Add(IsComplete ? "upgrade-check: ok" : "upgrade-check: incomplete");
        return string.Join(Environment.NewLine, lines);
    }
}

/// <summary>Builds a deterministic compatibility report from JSON upcasters.</summary>
public static class MessageUpgradeInspector {
    /// <summary>Analyzes the registered upcasters.</summary>
    public static MessageUpgradeReport Analyze(IEnumerable<IMessageUpcaster>? upcasters) {
        var warnings = new List<string>();
        var paths = new List<MessageUpgradePath>();

        foreach(var group in (upcasters ?? []).GroupBy(static upcaster => upcaster.MessageType)) {
            paths.Add(BuildPath(group, warnings));
        }

        return new MessageUpgradeReport(
            [.. paths.OrderBy(static path => path.MessageType, StringComparer.Ordinal)],
            warnings);
    }

    private static MessageUpgradePath BuildPath(IGrouping<Type, IMessageUpcaster> group, List<string> warnings) {
        var ordered = group.OrderBy(static upcaster => upcaster.FromVersion).ToList();
        var steps = new List<MessageUpgradeStep>();
        var gaps = new List<string>();
        var seen = new HashSet<int>();

        foreach(var upcaster in ordered) {
            if(!seen.Add(upcaster.FromVersion)) {
                warnings.Add($"{group.Key.Name}: duplicate upcaster from version {upcaster.FromVersion}.");
                continue;
            }

            if(upcaster.ToVersion <= upcaster.FromVersion) {
                warnings.Add($"{group.Key.Name}: upcaster {upcaster.GetType().Name} does not increase the version.");
                continue;
            }

            steps.Add(new MessageUpgradeStep(upcaster.FromVersion, upcaster.ToVersion, upcaster.GetType().Name));
        }

        var current = steps.Count == 0 ? 1 : steps.Max(static step => step.ToVersion);
        for(var version = 1; version < current; version++) {
            if(!steps.Any(step => step.FromVersion == version)) {
                gaps.Add($"missing upcaster from version {version} to version {version + 1}.");
            }
        }

        return new MessageUpgradePath(group.Key.Name, current, steps, gaps);
    }
}
