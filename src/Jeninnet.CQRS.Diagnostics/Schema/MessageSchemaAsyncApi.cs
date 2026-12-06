//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//
namespace Jeninnet.CQRS.Diagnostics.Schema;

/// <summary>
/// Exports a schema manifest as a deterministic AsyncAPI 3.x document. The manifest remains the
/// single source of message payloads; this writer only adds channels, operations, headers, and
/// versioning metadata.
/// </summary>
/// <remarks>
/// The default route for a message is a receive channel named <c>cqrs.{full-name}</c>. CLI callers
/// supply routes from <see cref="Transports.TransportNamingConvention"/>, so the document reflects
/// the same queue/topic names the application uses. Servers and credentials are deliberately not
/// emitted; add them in a downstream deployment-specific overlay when needed.
/// </remarks>
public static class MessageSchemaAsyncApi {
    /// <summary>Gets the AsyncAPI specification version emitted by this writer.</summary>
    public const string CurrentVersion = "3.1.0";

    private const string HeadersSchemaName = "CqrsTransportHeaders";

    private static readonly JsonSerializerOptions _options = new() {
        WriteIndented = true,
    };

    /// <summary>Writes the manifest as an AsyncAPI 3.x document.</summary>
    /// <param name="manifest">The schema manifest to export.</param>
    /// <param name="options">Optional document title, version, content type, and routes.</param>
    /// <returns>A deterministic AsyncAPI JSON document with LF line endings.</returns>
    /// <exception cref="ArgumentException">The title, API version, or a route address is empty.</exception>
    public static string Write(MessageSchemaManifest manifest, AsyncApiExportOptions? options = null) {
        Guard.NotNull(manifest);
        options ??= new AsyncApiExportOptions();

        var title = RequireText(options.Title, nameof(options.Title));
        var apiVersion = RequireText(options.Version, nameof(options.Version));
        var definitions = MessageSchemaJsonSchema.BuildDefinitionEntries(manifest);
        var usedSchemaNames = new HashSet<string>(definitions.Select(static definition => definition.Name), StringComparer.Ordinal);
        var headersName = UniqueName(HeadersSchemaName, usedSchemaNames);
        var schemas = new JsonObject {
            [headersName] = BuildHeadersSchema(),
        };

        foreach(var definition in definitions) {
            schemas[definition.Name] = definition.Schema;
        }

        var messages = new JsonObject();
        foreach(var definition in definitions) {
            messages[definition.Name] = BuildMessage(definition, headersName);
        }

        var channels = new JsonObject();
        var operations = new JsonObject();
        var usedChannels = new HashSet<string>(StringComparer.Ordinal);
        var usedOperations = new HashSet<string>(StringComparer.Ordinal);

        foreach(var definition in definitions) {
            var route = ResolveRoute(options.Routes, definition.Message);
            var channelId = UniqueName($"{definition.Name}Channel", usedChannels);
            channels[channelId] = BuildChannel(definition, route);
            operations[UniqueName(OperationId(route.Role, definition.Name), usedOperations)] = BuildOperation(definition, route, channelId);
        }

        var info = new JsonObject {
            ["title"] = title,
            ["version"] = apiVersion,
            ["x-cqrs-manifest-version"] = manifest.SchemaVersion,
        };

        if(!StringCompat.IsNullOrWhiteSpace(options.Description)) {
            info["description"] = options.Description;
        }

        var root = new JsonObject {
            ["asyncapi"] = CurrentVersion,
            ["info"] = info,
        };

        var defaultContentType = ResolveDefaultContentType(manifest, options.DefaultContentType);
        if(defaultContentType is not null) {
            root["defaultContentType"] = defaultContentType;
        }

        root["channels"] = channels;
        root["operations"] = operations;
        root["components"] = new JsonObject {
            ["schemas"] = schemas,
            ["messages"] = messages,
        };

        return MessageSchemaJson.Normalize(root.ToJsonString(_options));
    }

    private static JsonObject BuildMessage(MessageSchemaJsonSchema.MessageSchemaDefinition definition, string headersName) {
        var message = new JsonObject {
            ["name"] = definition.Name,
            ["title"] = definition.Message.Name,
            ["contentType"] = definition.Message.ContentType,
            ["headers"] = Reference($"#/components/schemas/{headersName}"),
            ["payload"] = Reference($"#/components/schemas/{definition.Name}"),
            ["x-cqrs-message-type"] = definition.Message.FullName,
            ["x-cqrs-message-version"] = definition.Message.Version,
        };

        if(!StringCompat.IsNullOrWhiteSpace(definition.Message.Owner)) {
            message["x-cqrs-owner"] = definition.Message.Owner;
        }

        return message;
    }

    private static JsonObject BuildChannel(
        MessageSchemaJsonSchema.MessageSchemaDefinition definition,
        AsyncApiMessageRoute route) =>
        new() {
            ["address"] = RequireText(route.Address, $"Routes[{definition.Message.FullName}].Address"),
            ["title"] = definition.Message.Name,
            ["description"] = $"Transport channel for {definition.Message.FullName} v{definition.Message.Version}.",
            ["messages"] = new JsonObject {
                [definition.Name] = Reference($"#/components/messages/{definition.Name}"),
            },
        };

    private static JsonObject BuildOperation(
        MessageSchemaJsonSchema.MessageSchemaDefinition definition,
        AsyncApiMessageRoute route,
        string channelId) =>
        new() {
            ["action"] = route.Role is AsyncApiMessageRole.Send ? "send" : "receive",
            ["channel"] = Reference($"#/channels/{channelId}"),
            ["summary"] = $"{Role(route.Role)} {definition.Message.Name} v{definition.Message.Version}",
            ["messages"] = new JsonArray(Reference($"#/channels/{channelId}/messages/{definition.Name}")),
        };

    private static JsonObject BuildHeadersSchema() =>
        new() {
            ["type"] = "object",
            ["description"] = "Application headers carried with a Jeninnet message, including correlation and W3C trace context.",
            ["properties"] = new JsonObject {
                ["x-message-id"] = StringSchema(),
                ["x-correlation-id"] = StringSchema(),
                ["x-causation-id"] = StringSchema(),
                [TransportHeaders.Tenant] = StringSchema(),
                [TransportHeaders.TraceParent] = StringSchema(),
                [TransportHeaders.TraceState] = StringSchema(),
                [TransportHeaders.Baggage] = StringSchema(),
            },
            ["additionalProperties"] = true,
        };

    private static JsonObject StringSchema() => new() {
        ["type"] = "string",
    };

    private static JsonObject Reference(string target) => new() {
        ["$ref"] = target,
    };

    private static AsyncApiMessageRoute ResolveRoute(
        IReadOnlyDictionary<string, AsyncApiMessageRoute>? routes,
        MessageSchema message) {
        if(routes is not null && routes.TryGetValue(message.FullName, out var configured)) {
            return configured;
        }

        return new AsyncApiMessageRoute($"cqrs.{SafeAddress(message.FullName)}");
    }

    private static string? ResolveDefaultContentType(MessageSchemaManifest manifest, string? configured) {
        if(!StringCompat.IsNullOrWhiteSpace(configured)) {
            return configured;
        }

        var contentTypes = manifest.Messages
            .Select(static message => message.ContentType)
            .Distinct(StringComparer.Ordinal)
            .ToList();

        return contentTypes.Count is 1 ? contentTypes[0] : null;
    }

    private static string OperationId(AsyncApiMessageRole role, string messageName) =>
        string.Concat(role is AsyncApiMessageRole.Send ? "send" : "receive", messageName);

    private static string Role(AsyncApiMessageRole role) =>
        role is AsyncApiMessageRole.Send ? "Send" : "Receive";

    private static string RequireText(string? value, string name) =>
        StringCompat.IsNullOrWhiteSpace(value)
            ? throw new ArgumentException("The value must not be empty.", name)
            : value!;

    private static string UniqueName(string name, HashSet<string> used) {
        if(used.Add(name)) {
            return name;
        }

        var suffix = 2;

        while(!used.Add($"{name}_{suffix++}")) {
            // Keep trying a deterministic suffix.
        }

        return $"{name}_{suffix - 1}";
    }

    private static string SafeAddress(string fullName) {
        var builder = new StringBuilder(fullName.Length);

        foreach(var character in fullName) {
            builder.Append(char.IsLetterOrDigit(character) || character is '.' or '_' or '-'
                ? character
                : '-');
        }

        return builder.Length is 0 ? "message" : builder.ToString();
    }
}
