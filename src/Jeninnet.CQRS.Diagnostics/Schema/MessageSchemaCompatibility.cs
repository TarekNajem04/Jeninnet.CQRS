//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//
namespace Jeninnet.CQRS.Diagnostics.Schema;

/// <summary>
/// Compares a committed schema baseline with the current manifest. At the same message version,
/// only additive optional properties and relaxing changes are compatible. A message version bump
/// is the explicit review point for breaking property changes.
/// </summary>
public static class MessageSchemaCompatibility {
    private const string NoOwner = "(none)";
    /// <summary>Compares two manifests.</summary>
    /// <param name="baseline">The committed baseline.</param>
    /// <param name="current">The current generated manifest.</param>
    /// <returns>The deterministic compatibility report.</returns>
    public static MessageSchemaCompatibilityReport Check(MessageSchemaManifest baseline, MessageSchemaManifest current) {
        Guard.NotNull(baseline);
        Guard.NotNull(current);

        var breaking = new List<MessageSchemaChange>();
        var compatible = new List<MessageSchemaChange>();
        var warnings = new List<string>();
        var baselineMessages = baseline.Messages.ToDictionary(static message => message.FullName, StringComparer.Ordinal);
        var currentMessages = current.Messages.ToDictionary(static message => message.FullName, StringComparer.Ordinal);

        foreach(var removed in baselineMessages.Values.Where(message => !currentMessages.ContainsKey(message.FullName))) {
            breaking.Add(new MessageSchemaChange(removed.FullName, "message-removed", null, "message was removed"));
        }

        foreach(var message in currentMessages.Values) {
            if(!baselineMessages.TryGetValue(message.FullName, out var previous)) {
                compatible.Add(new MessageSchemaChange(message.FullName, "message-added", null, "message was added"));
                continue;
            }

            if(message.Version < previous.Version) {
                breaking.Add(new MessageSchemaChange(
                    message.FullName,
                    "version-decreased",
                    null,
                    $"version decreased from {previous.Version} to {message.Version}"));

                continue;
            }

            if(!string.Equals(message.ContentType, previous.ContentType, StringComparison.OrdinalIgnoreCase)) {
                breaking.Add(new MessageSchemaChange(
                    message.FullName,
                    "content-type-changed",
                    null,
                    $"content type changed from '{previous.ContentType}' to '{message.ContentType}'"));
            }

            if(!string.Equals(message.Owner, previous.Owner, StringComparison.Ordinal)) {
                warnings.Add($"{message.FullName}: schema owner changed from '{previous.Owner ?? NoOwner}' to '{message.Owner ?? NoOwner}'.");
            }

            if(message.Version > previous.Version) {
                warnings.Add(
                    $"{message.FullName}: version {previous.Version} -> {message.Version}; property compatibility is reviewed through the version bump.");
                continue;
            }

            CompareProperties(previous, message, breaking, compatible);
        }

        breaking.Sort(CompareChanges);
        compatible.Sort(CompareChanges);

        return new MessageSchemaCompatibilityReport(breaking.Count == 0, breaking, compatible, warnings);
    }

    private static void CompareProperties(
        MessageSchema previous,
        MessageSchema current,
        List<MessageSchemaChange> breaking,
        List<MessageSchemaChange> compatible) {
        var previousProperties = previous.Properties.ToDictionary(static property => property.Name, StringComparer.Ordinal);
        var currentProperties = current.Properties.ToDictionary(static property => property.Name, StringComparer.Ordinal);

        CompareRemoved(current, previousProperties, currentProperties, breaking);
        CompareAdded(current, previousProperties, currentProperties, breaking, compatible);

        foreach(var property in currentProperties.Values) {
            if(previousProperties.TryGetValue(property.Name, out var prior)) {
                CompareProperty(current, prior, property, breaking, compatible);
            }
        }
    }

    private static void CompareRemoved(
        MessageSchema current,
        Dictionary<string, MessageSchemaProperty> previousProperties,
        Dictionary<string, MessageSchemaProperty> currentProperties,
        List<MessageSchemaChange> breaking) {
        foreach(var removed in previousProperties.Values.Where(property => !currentProperties.ContainsKey(property.Name))) {
            breaking.Add(new MessageSchemaChange(current.FullName, "property-removed", removed.Name, "property was removed"));
        }
    }

    private static void CompareAdded(
        MessageSchema current,
        Dictionary<string, MessageSchemaProperty> previousProperties,
        Dictionary<string, MessageSchemaProperty> currentProperties,
        List<MessageSchemaChange> breaking,
        List<MessageSchemaChange> compatible) {
        foreach(var added in currentProperties.Values.Where(property => !previousProperties.ContainsKey(property.Name))) {
            if(added.Required && !added.Nullable) {
                breaking.Add(new MessageSchemaChange(current.FullName, "property-required-added", added.Name, "a required, non-nullable property was added"));
            } else {
                compatible.Add(new MessageSchemaChange(current.FullName, "property-optional-added", added.Name, "an optional or nullable property was added"));
            }
        }
    }

    private static void CompareProperty(
        MessageSchema current,
        MessageSchemaProperty prior,
        MessageSchemaProperty property,
        List<MessageSchemaChange> breaking,
        List<MessageSchemaChange> compatible) {
        if(!prior.Required && property.Required) {
            breaking.Add(new MessageSchemaChange(current.FullName, "property-became-required", property.Name, "property became required"));
        } else if(prior.Required && !property.Required) {
            compatible.Add(new MessageSchemaChange(current.FullName, "property-became-optional", property.Name, "property became optional"));
        }

        if(prior.Nullable && !property.Nullable) {
            breaking.Add(new MessageSchemaChange(current.FullName, "property-became-non-nullable", property.Name, "property is no longer nullable"));
        } else if(!prior.Nullable && property.Nullable) {
            compatible.Add(new MessageSchemaChange(current.FullName, "property-became-nullable", property.Name, "property became nullable"));
        }

        CompareShape(current.FullName, property.Name, "type", prior.JsonType, property.JsonType, breaking);
        CompareShape(current.FullName, property.Name, "format", prior.Format, property.Format, breaking);
        CompareShape(current.FullName, property.Name, "item type", prior.ItemJsonType, property.ItemJsonType, breaking);
        CompareShape(current.FullName, property.Name, "item format", prior.ItemFormat, property.ItemFormat, breaking);

        CompareEnums(current.FullName, property.Name, prior.EnumValues, property.EnumValues, breaking, compatible);
    }

    private static void CompareShape(
        string messageType,
        string property,
        string label,
        string? previous,
        string? current,
        List<MessageSchemaChange> breaking) {
        if(string.Equals(previous, current, StringComparison.Ordinal)) {
            return;
        }

        breaking.Add(new MessageSchemaChange(
            messageType,
            $"property-{label.Replace(" ", "-")}-changed",
            property,
            $"{label} changed from '{previous ?? NoOwner}' to '{current ?? NoOwner}'"));
    }

    private static void CompareEnums(
        string messageType,
        string property,
        IReadOnlyList<string>? previous,
        IReadOnlyList<string>? current,
        List<MessageSchemaChange> breaking,
        List<MessageSchemaChange> compatible) {
        var previousValues = new HashSet<string>(previous ?? [], StringComparer.Ordinal);
        var currentValues = new HashSet<string>(current ?? [], StringComparer.Ordinal);

        foreach(var removed in previousValues.Where(value => !currentValues.Contains(value))) {
            breaking.Add(new MessageSchemaChange(
                messageType,
                "enum-value-removed",
                property,
                $"enum value '{removed}' was removed"));
        }

        foreach(var added in currentValues.Where(value => !previousValues.Contains(value))) {
            compatible.Add(new MessageSchemaChange(
                messageType,
                "enum-value-added",
                property,
                $"enum value '{added}' was added"));
        }
    }

    private static int CompareChanges(MessageSchemaChange left, MessageSchemaChange right) {
        var result = string.CompareOrdinal(left.MessageType, right.MessageType);
        if(result != 0) {
            return result;
        }

        result = string.CompareOrdinal(left.Property ?? string.Empty, right.Property ?? string.Empty);
        if(result != 0) {
            return result;
        }

        return string.CompareOrdinal(left.Kind, right.Kind);
    }
}
