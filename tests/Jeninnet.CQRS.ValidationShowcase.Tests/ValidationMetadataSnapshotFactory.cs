//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//
namespace Jeninnet.CQRS.ValidationShowcase.Tests;

internal sealed record ValidationMetadataSnapshot(
    DescriptorSnapshot Descriptor,
    SchemaSnapshot JsonSchema,
    ClientRulesSnapshot ClientRules,
    ProblemDetailsSnapshot ProblemDetails);

internal sealed record DescriptorSnapshot(
    string Validator,
    string? Model,
    IReadOnlyList<RuleSnapshot> Rules);

internal sealed record RuleSnapshot(
    string Path,
    string Kind,
    string? ErrorCode,
    IReadOnlyDictionary<string, string> Parameters);

internal sealed record SchemaSnapshot(
    IReadOnlyDictionary<string, SchemaPropertySnapshot> Properties);

internal sealed record SchemaPropertySnapshot(
    string Type,
    bool Required,
    int? MinLength,
    string? Format,
    decimal? ExclusiveMinimum,
    int? MinItems);

internal sealed record ClientRulesSnapshot(
    string SchemaVersion,
    IReadOnlyList<ClientValidatorSnapshot> Validators);

internal sealed record ClientValidatorSnapshot(
    string Name,
    string? Type,
    IReadOnlyList<ClientMemberSnapshot> Members);

internal sealed record ClientMemberSnapshot(
    string Name,
    IReadOnlyList<ClientRuleSnapshot> Rules);

internal sealed record ClientRuleSnapshot(
    string Rule,
    string? ErrorCode,
    bool ServerOnly,
    IReadOnlyDictionary<string, string> Parameters);

internal sealed record ProblemDetailsSnapshot(
    IReadOnlyDictionary<string, ProblemDetailEntry> Errors);

internal sealed record ProblemDetailEntry(
    IReadOnlyList<string> Messages,
    IReadOnlyList<string> ErrorCodes);

internal static class ValidationMetadataSnapshotFactory {
    private static readonly JsonSerializerOptions _canonicalJson = new() {
        WriteIndented = false,
    };

    private static readonly JsonSerializerOptions _snapshotJson = new() {
        WriteIndented = true,
        IndentSize = 4,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    public static ValidationMetadataSnapshot Create(
        IValidationDescriptorProvider provider,
        string schemaJson,
        string clientRulesJson,
        IEnumerable<ValidationError> errors) =>
        new(
            Describe(provider.Describe()),
            ReadSchema(schemaJson),
            ReadClientRules(clientRulesJson),
            ReadProblemDetails(errors));

    public static DescriptorSnapshot Describe(IValidationDescriptor descriptor) =>
        new(descriptor.ValidatorName, descriptor.ValidatedType?.FullName, Flatten(descriptor));

    public static IReadOnlyList<RuleSnapshot> Flatten(IValidationDescriptor descriptor) {
        var rules = new List<RuleSnapshot>();

        foreach(var member in descriptor.Members) {
            AddMember(member, member.Name, rules);
        }

        return [.. rules
            .OrderBy(static rule => rule.Path, StringComparer.Ordinal)
            .ThenBy(static rule => rule.Kind, StringComparer.Ordinal)];
    }

    public static SchemaSnapshot ReadSchema(string json) {
        using var document = JsonDocument.Parse(json);
        var root = document.RootElement;
        var definitions = root.TryGetProperty("$defs", out var defs) ? defs : default;
        var properties = new SortedDictionary<string, SchemaPropertySnapshot>(StringComparer.Ordinal);

        ReadObject(root, string.Empty, definitions, properties, depth: 0);

        return new SchemaSnapshot(properties);
    }

    public static ClientRulesSnapshot ReadClientRules(string json) {
        using var document = JsonDocument.Parse(json);
        var root = document.RootElement;
        var validators = new List<ClientValidatorSnapshot>();

        if(root.TryGetProperty("validators", out var validatorArray)) {
            foreach(var validator in validatorArray.EnumerateArray()) {
                var members = new List<ClientMemberSnapshot>();

                if(validator.TryGetProperty("members", out var memberArray)) {
                    foreach(var member in memberArray.EnumerateArray()) {
                        var rules = new List<ClientRuleSnapshot>();

                        foreach(var rule in member.GetProperty("rules").EnumerateArray()) {
                            rules.Add(new ClientRuleSnapshot(
                                rule.GetProperty("rule").GetString()!,
                                rule.TryGetProperty("errorCode", out var errorCode) ? errorCode.GetString() : null,
                                rule.TryGetProperty("serverOnly", out var serverOnly) && serverOnly.GetBoolean(),
                                ReadParameters(rule)));
                        }

                        members.Add(new ClientMemberSnapshot(member.GetProperty("name").GetString()!, rules));
                    }
                }

                validators.Add(new ClientValidatorSnapshot(
                    validator.GetProperty("name").GetString()!,
                    validator.TryGetProperty("type", out var type) ? type.GetString() : null,
                    [.. members.OrderBy(static member => member.Name, StringComparer.Ordinal)]));
            }
        }

        return new ClientRulesSnapshot(
            root.GetProperty("schemaVersion").GetString()!,
            [.. validators.OrderBy(static validator => validator.Name, StringComparer.Ordinal)]);
    }

    public static ProblemDetailsSnapshot ReadProblemDetails(IEnumerable<ValidationError> errors) {
        var errorList = errors as IReadOnlyList<ValidationError> ?? [.. errors];
        var projected = errorList.ToProblemErrors();
        var messagesByPath = projected
            .GroupBy(static pair => NormalizePath(pair.Key), StringComparer.Ordinal)
            .ToDictionary(
                static group => group.Key,
                static group => group.SelectMany(static pair => pair.Value).ToArray(),
                StringComparer.Ordinal);
        var codesByPath = errorList
            .Where(static error => error.ErrorCode is not null)
            .GroupBy(static error => NormalizePath(error.MemberName), StringComparer.Ordinal)
            .ToDictionary(
                static group => group.Key,
                static group => group.Select(static error => error.ErrorCode!)
                    .OrderBy(static code => code, StringComparer.Ordinal)
                    .ToArray(),
                StringComparer.Ordinal);
        var paths = messagesByPath.Keys
            .Concat(codesByPath.Keys)
            .Distinct(StringComparer.Ordinal)
            .OrderBy(static path => path, StringComparer.Ordinal);
        var entries = new SortedDictionary<string, ProblemDetailEntry>(StringComparer.Ordinal);

        foreach(var path in paths) {
            entries[path] = new ProblemDetailEntry(
                messagesByPath.GetValueOrDefault(path) ?? [],
                codesByPath.GetValueOrDefault(path) ?? []);
        }

        return new ProblemDetailsSnapshot(entries);
    }

    public static string Serialize(ValidationMetadataSnapshot snapshot) =>
        JsonSerializer.Serialize(snapshot, _snapshotJson);

    public static string NormalizePath(string path) {
        var bracket = path.IndexOf('[', StringComparison.Ordinal);

        if(bracket < 0) {
            return path;
        }

        var normalized = new StringBuilder(path.Length);
        var index = 0;

        while(index < path.Length) {
            if(path[index] == '[') {
                var close = path.IndexOf(']', index + 1);

                if(close > index + 1 && IsIndex(path.AsSpan(index + 1, close - index - 1))) {
                    normalized.Append("[]");
                    index = close + 1;
                    continue;
                }
            }

            normalized.Append(path[index]);
            index++;
        }

        return normalized.ToString();
    }

    private static void AddMember(
        IValidationMemberDescriptor member,
        string path,
        List<RuleSnapshot> rules) {
        foreach(var rule in member.Rules) {
            rules.Add(new RuleSnapshot(
                path,
                rule.Kind,
                rule.ErrorCode,
                ReadParameters(rule.Parameters)));

            if((rule.Kind is "Nested" or "ForEach") &&
               rule is ValidationRuleDescriptor { NestedDescriptor: { } nested }) {
                var separator = rule.Kind == "ForEach" ? "[]." : ".";

                foreach(var nestedMember in nested.Members) {
                    AddMember(nestedMember, $"{path}{separator}{nestedMember.Name}", rules);
                }
            }
        }
    }

    private static IReadOnlyDictionary<string, string> ReadParameters(
        IReadOnlyDictionary<string, object?> parameters) =>
        parameters
            .OrderBy(static pair => pair.Key, StringComparer.Ordinal)
            .ToDictionary(
                static pair => pair.Key,
                static pair => SerializeParameter(pair.Value),
                StringComparer.Ordinal);

    private static IReadOnlyDictionary<string, string> ReadParameters(JsonElement rule) {
        if(!rule.TryGetProperty("params", out var parameters)) {
            return new SortedDictionary<string, string>(StringComparer.Ordinal);
        }

        return parameters
            .EnumerateObject()
            .OrderBy(static property => property.Name, StringComparer.Ordinal)
            .ToDictionary(
                static property => property.Name,
                static property => property.Value.GetRawText(),
                StringComparer.Ordinal);
    }

    private static string SerializeParameter(object? value) =>
        value is null
            ? "null"
            : JsonSerializer.Serialize(value, value.GetType(), _canonicalJson);

    private static void ReadObject(
        JsonElement schema,
        string prefix,
        JsonElement definitions,
        SortedDictionary<string, SchemaPropertySnapshot> properties,
        int depth) {
        if(depth > 32 || !schema.TryGetProperty("properties", out var propertyMap)) {
            return;
        }

        var required = ReadRequired(schema);

        foreach(var property in propertyMap.EnumerateObject()) {
            ReadProperty(
                property.Value,
                $"{prefix}{property.Name}",
                required.Contains(property.Name),
                definitions,
                properties,
                depth);
        }
    }

    private static void ReadProperty(
        JsonElement schema,
        string path,
        bool required,
        JsonElement definitions,
        SortedDictionary<string, SchemaPropertySnapshot> properties,
        int depth) {
        var effective = Resolve(schema, definitions) ?? schema;
        var type = GetString(effective, "type") ?? GetString(schema, "type");
        var hasChildren = effective.TryGetProperty("properties", out _) ||
            effective.TryGetProperty("items", out _);

        if(type is not null &&
           (required ||
            hasChildren ||
            GetInt(effective, "minLength") is not null ||
            GetString(effective, "format") is not null ||
            GetDecimal(effective, "exclusiveMinimum") is not null ||
            GetInt(effective, "minItems") is not null)) {
            properties[path] = new SchemaPropertySnapshot(
                type,
                required,
                GetInt(effective, "minLength"),
                GetString(effective, "format"),
                GetDecimal(effective, "exclusiveMinimum"),
                GetInt(effective, "minItems"));
        }

        if(effective.TryGetProperty("properties", out _)) {
            ReadObject(effective, $"{path}.", definitions, properties, depth + 1);
            return;
        }

        if(effective.TryGetProperty("items", out var items)) {
            var item = Resolve(items, definitions) ?? items;

            if(item.TryGetProperty("properties", out _)) {
                ReadObject(item, $"{path}[].", definitions, properties, depth + 1);
            }
        }
    }

    private static JsonElement? Resolve(JsonElement schema, JsonElement definitions) {
        if(!schema.TryGetProperty("$ref", out var reference) ||
           reference.GetString() is not { } referenceValue ||
           !referenceValue.StartsWith("#/$defs/", StringComparison.Ordinal)) {
            return null;
        }

        var name = referenceValue["#/$defs/".Length..];

        return definitions.ValueKind == JsonValueKind.Object &&
            definitions.TryGetProperty(name, out var definition)
            ? definition
            : null;
    }

    private static HashSet<string> ReadRequired(JsonElement schema) {
        var required = new HashSet<string>(StringComparer.Ordinal);

        if(schema.TryGetProperty("required", out var requiredArray) &&
           requiredArray.ValueKind == JsonValueKind.Array) {
            foreach(var item in requiredArray.EnumerateArray()) {
                if(item.GetString() is { } name) {
                    required.Add(name);
                }
            }
        }

        return required;
    }

    private static string? GetString(JsonElement schema, string name) =>
        schema.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : null;

    private static int? GetInt(JsonElement schema, string name) =>
        schema.TryGetProperty(name, out var value) && value.TryGetInt32(out var number)
            ? number
            : null;

    private static decimal? GetDecimal(JsonElement schema, string name) =>
        schema.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Number
            ? value.GetDecimal()
            : null;

    private static bool IsIndex(ReadOnlySpan<char> value) {
        if(value.IsEmpty) {
            return false;
        }

        foreach(var character in value) {
            if(!char.IsAsciiDigit(character)) {
                return false;
            }
        }

        return true;
    }
}
