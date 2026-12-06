//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//
namespace Jeninnet.CQRS.Diagnostics.Schema;

/// <summary>Exports a schema manifest as an OpenAPI 3.1 document.</summary>
public static class MessageSchemaOpenApi {
    private static readonly JsonSerializerOptions _options = new() {
        WriteIndented = true,
    };

    /// <summary>Writes the manifest as OpenAPI components.</summary>
    /// <param name="manifest">The manifest to export.</param>
    /// <returns>The OpenAPI document.</returns>
    public static string Write(MessageSchemaManifest manifest) {
        Guard.NotNull(manifest);

        var schemas = new JsonObject();
        foreach(var (name, schema) in MessageSchemaJsonSchema.BuildDefinitions(manifest)) {
            schemas[name] = schema;
        }

        var root = new JsonObject {
            ["openapi"] = "3.1.0",
            ["info"] = new JsonObject {
                ["title"] = "Jeninnet CQRS message schemas",
                ["version"] = "1.0.0",
            },
            ["paths"] = new JsonObject(),
            ["components"] = new JsonObject {
                ["schemas"] = schemas,
            },
        };

        return MessageSchemaJson.Normalize(root.ToJsonString(_options));
    }
}
