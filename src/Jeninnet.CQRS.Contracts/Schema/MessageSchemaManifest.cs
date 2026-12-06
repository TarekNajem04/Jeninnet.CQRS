//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//
namespace Jeninnet.CQRS.Schema;

/// <summary>
/// Deterministic catalogue of the message contracts in one assembly. The manifest is a build
/// artifact: commit the baseline, generate the current manifest in CI, and compare the two.
/// </summary>
/// <param name="SchemaVersion">The manifest format version.</param>
/// <param name="Messages">Message schemas ordered by full type name.</param>
public sealed record MessageSchemaManifest(int SchemaVersion, IReadOnlyList<MessageSchema> Messages) {
    /// <summary>The manifest format version emitted by the current tooling.</summary>
    public const int CurrentSchemaVersion = 1;
}

/// <summary>One message contract in the schema manifest.</summary>
/// <param name="FullName">The stable full type name used as the manifest identity.</param>
/// <param name="Name">The simple type name used for display and JSON Schema definitions.</param>
/// <param name="Version">The declared <c>[MessageVersion]</c>, or 1 when absent.</param>
/// <param name="ContentType">The payload media type.</param>
/// <param name="Properties">Properties ordered by JSON name.</param>
/// <param name="Owner">The optional team or owner declared with <c>[MessageSchemaOwner]</c>.</param>
public sealed record MessageSchema(
    string FullName,
    string Name,
    int Version,
    string ContentType,
    IReadOnlyList<MessageSchemaProperty> Properties,
    string? Owner = null);

/// <summary>One JSON property in a message schema.</summary>
/// <param name="Name">The camelCase or <c>[JsonPropertyName]</c> name.</param>
/// <param name="JsonType">The JSON type: string, integer, number, boolean, object, or array.</param>
/// <param name="Required">Whether the property must be present.</param>
/// <param name="Nullable">Whether the property value may be null.</param>
/// <param name="Format">The JSON Schema format, such as uuid or date-time.</param>
/// <param name="ItemJsonType">The item or dictionary-value JSON type for arrays and maps.</param>
/// <param name="ItemFormat">The item or dictionary-value format.</param>
/// <param name="EnumValues">Allowed values as invariant strings, sorted.</param>
/// <param name="ClrType">The CLR type name, for diagnostics only; compatibility compares JSON shape.</param>
public sealed record MessageSchemaProperty(
    string Name,
    string JsonType,
    bool Required,
    bool Nullable,
    string? Format = null,
    string? ItemJsonType = null,
    string? ItemFormat = null,
    IReadOnlyList<string>? EnumValues = null,
    string? ClrType = null);

/// <summary>One property or message compatibility finding.</summary>
/// <param name="MessageType">The full message type name.</param>
/// <param name="Kind">The stable finding kind, such as <c>property-added-required</c>.</param>
/// <param name="Property">The property name, or <see langword="null"/> for message-level findings.</param>
/// <param name="Detail">A human-readable description.</param>
public sealed record MessageSchemaChange(
    string MessageType,
    string Kind,
    string? Property,
    string Detail);

/// <summary>The result of comparing a committed schema baseline with the current manifest.</summary>
/// <param name="IsCompatible">Whether the current manifest is backward compatible.</param>
/// <param name="Breaking">Changes that require a message version bump or removal.</param>
/// <param name="Compatible">Additive or relaxing changes.</param>
/// <param name="Warnings">Version bumps, ownership changes, and other review notes.</param>
public sealed record MessageSchemaCompatibilityReport(
    bool IsCompatible,
    IReadOnlyList<MessageSchemaChange> Breaking,
    IReadOnlyList<MessageSchemaChange> Compatible,
    IReadOnlyList<string> Warnings) {
    /// <summary>Returns a stable, secret-free text block.</summary>
    public string ToText() {
        var lines = new List<string>();

        foreach(var change in Breaking) {
            lines.Add($"breaking: {Format(change)}");
        }

        foreach(var change in Compatible) {
            lines.Add($"ok: {Format(change)}");
        }

        foreach(var warning in Warnings) {
            lines.Add($"warning: {warning}");
        }

        lines.Add(IsCompatible ? "schema-check: compatible" : "schema-check: incompatible");

        return string.Join(Environment.NewLine, lines);
    }

    private static string Format(MessageSchemaChange change) =>
        change.Property is null
            ? $"{change.MessageType}: {change.Detail}"
            : $"{change.MessageType}.{change.Property}: {change.Detail}";
}
