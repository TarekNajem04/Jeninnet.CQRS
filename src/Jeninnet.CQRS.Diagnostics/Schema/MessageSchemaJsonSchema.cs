//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//
namespace Jeninnet.CQRS.Diagnostics.Schema;

/// <summary>
/// Exports a schema manifest as one JSON Schema 2020-12 document with one definition per message.
/// </summary>
public static class MessageSchemaJsonSchema {
    private static readonly JsonSerializerOptions _options = new() {
        WriteIndented = true,
    };
    private const string ObjectSchemaType = "object";

    /// <summary>Writes the manifest as a JSON Schema document.</summary>
    /// <param name="manifest">The manifest to export.</param>
    /// <returns>The JSON Schema document.</returns>
    public static string Write(MessageSchemaManifest manifest) {
        Guard.NotNull(manifest);

        var definitions = new JsonObject();
        foreach(var (name, schema) in BuildDefinitions(manifest)) {
            definitions[name] = schema;
        }

        var root = new JsonObject {
            ["$schema"] = "https://json-schema.org/draft/2020-12/schema",
            ["title"] = "Jeninnet CQRS message schemas",
            ["type"] = ObjectSchemaType,
            ["$defs"] = definitions,
        };

        return MessageSchemaJson.Normalize(root.ToJsonString(_options));
    }

    internal static IReadOnlyList<(string Name, JsonObject Schema)> BuildDefinitions(MessageSchemaManifest manifest) =>
        [.. BuildDefinitionEntries(manifest).Select(static entry => (entry.Name, entry.Schema))];

    internal static IReadOnlyList<MessageSchemaDefinition> BuildDefinitionEntries(MessageSchemaManifest manifest) {
        var definitions = new List<MessageSchemaDefinition>();
        var used = new HashSet<string>(StringComparer.Ordinal);

        foreach(var message in manifest.Messages.OrderBy(static item => item.FullName, StringComparer.Ordinal)) {
            var name = Sanitize(message.Name);
            if(!used.Add(name)) {
                var fullName = Sanitize(message.FullName);
                name = fullName;
                var suffix = 2;

                while(!used.Add(name)) {
                    name = $"{fullName}_{suffix++}";
                }
            }

            definitions.Add(new MessageSchemaDefinition(message, name, BuildSchema(message)));
        }

        definitions.Sort(static (left, right) => string.CompareOrdinal(left.Name, right.Name));

        return definitions;
    }

    private static JsonObject BuildSchema(MessageSchema message) {
        var properties = new JsonObject();
        var required = new List<string>();

        foreach(var property in message.Properties.OrderBy(static item => item.Name, StringComparer.Ordinal)) {
            properties[property.Name] = BuildPropertySchema(property);

            if(property.Required) {
                required.Add(property.Name);
            }
        }

        var result = new JsonObject {
            ["type"] = ObjectSchemaType,
            ["properties"] = properties,
            ["additionalProperties"] = true,
        };

        if(required.Count > 0) {
            required.Sort(StringComparer.Ordinal);
            result["required"] = new JsonArray([.. required.Select(static name => JsonValue.Create(name))]);
        }

        return result;
    }

    private static JsonObject BuildPropertySchema(MessageSchemaProperty property) {
        var schema = new JsonObject {
            ["type"] = property.Nullable
                ? new JsonArray(property.JsonType, "null")
                : property.JsonType,
        };

        if(!string.IsNullOrWhiteSpace(property.Format)) {
            schema["format"] = property.Format;
        }

        if(property.EnumValues is { Count: > 0 }) {
            schema["enum"] = new JsonArray([.. property.EnumValues.Select(static value => JsonValue.Create(value))]);
        }

        if(property.JsonType == "array") {
            schema["items"] = BuildValueSchema(property.ItemJsonType, property.ItemFormat);
        } else if(property.JsonType == ObjectSchemaType) {
            schema["additionalProperties"] = property.ItemJsonType is null
                ? JsonValue.Create(true)
                : BuildValueSchema(property.ItemJsonType, property.ItemFormat);
        }

        return schema;
    }

    private static JsonObject BuildValueSchema(string? jsonType, string? format) {
        var schema = new JsonObject {
            ["type"] = jsonType ?? ObjectSchemaType,
        };

        if(!string.IsNullOrWhiteSpace(format)) {
            schema["format"] = format;
        }

        return schema;
    }

    internal sealed record MessageSchemaDefinition(MessageSchema Message, string Name, JsonObject Schema);

    private static string Sanitize(string value) {
        var builder = new StringBuilder(value.Length);

        foreach(var character in value) {
            builder.Append(char.IsLetterOrDigit(character) || character is '_' or '-' or '.'
                ? character
                : '_');
        }

        if(builder.Length == 0) {
            builder.Append("Message");
        }

        if(char.IsDigit(builder[0])) {
            builder.Insert(0, '_');
        }

        return builder.ToString();
    }
}
