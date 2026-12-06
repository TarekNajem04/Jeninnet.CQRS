//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//
namespace Jeninnet.CQRS.Diagnostics.Schema;

/// <summary>Deterministic JSON serialization for schema manifests.</summary>
public static class MessageSchemaJson {
    private static readonly JsonSerializerOptions _options = new() {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    /// <summary>Serializes a manifest with stable ordering and LF line endings.</summary>
    /// <param name="manifest">The manifest to write.</param>
    /// <returns>The manifest JSON.</returns>
    public static string Write(MessageSchemaManifest manifest) {
        Guard.NotNull(manifest);

        return Normalize(JsonSerializer.Serialize(manifest, _options));
    }

    /// <summary>Reads a manifest and validates its format version.</summary>
    /// <param name="json">The manifest JSON.</param>
    /// <returns>The parsed manifest.</returns>
    public static MessageSchemaManifest Read(string json) {
        Guard.NotNullOrWhiteSpace(json);

        var manifest = JsonSerializer.Deserialize<MessageSchemaManifest>(json, _options)
            ?? throw new InvalidOperationException("The schema manifest is empty.");

        if(manifest.SchemaVersion != MessageSchemaManifest.CurrentSchemaVersion) {
            throw new InvalidOperationException(
                $"Schema manifest version {manifest.SchemaVersion} is not supported; expected {MessageSchemaManifest.CurrentSchemaVersion}.");
        }

        return manifest;
    }

    internal static string Normalize(string json) =>
        json.Replace("\r\n", "\n").TrimEnd() + "\n";
}
