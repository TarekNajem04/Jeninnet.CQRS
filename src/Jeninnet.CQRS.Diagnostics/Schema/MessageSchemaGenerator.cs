//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//
namespace Jeninnet.CQRS.Diagnostics.Schema;

/// <summary>
/// Builds a deterministic schema manifest from message types. Reflection is used only by the
/// build-time CLI; the runtime pipeline never calls this generator.
/// </summary>
public static class MessageSchemaGenerator {
    private const string StringSchemaType = "string";
    private const string ObjectSchemaType = "object";
    private const string IntegerSchemaType = "integer";
    private const string NumberSchemaType = "number";
    private const string BooleanSchemaType = "boolean";
    private const string Int32Format = "int32";
    private const string Int64Format = "int64";
    private const string FloatFormat = "float";
    private const string DoubleFormat = "double";
    private const string DecimalFormat = "decimal";
    private static readonly Dictionary<Type, (string JsonType, string? Format)> _simpleShapes = CreateSimpleShapes();

    /// <summary>
    /// Generates a manifest from the message types in an assembly, or from an explicit set.
    /// Message and property ordering is stable, so repeated runs produce byte-identical output.
    /// </summary>
    /// <param name="assembly">The assembly to inspect when <paramref name="messageTypes"/> is null.</param>
    /// <param name="messageTypes">Optional explicit message types.</param>
    /// <param name="contentType">The payload media type. Defaults to application/json.</param>
    /// <returns>The deterministic manifest.</returns>
    [RequiresUnreferencedCode("Message schema generation inspects message types and properties by reflection.")]
    public static MessageSchemaManifest Generate(
        Assembly assembly,
        IEnumerable<Type>? messageTypes = null,
        string contentType = "application/json") {
        Guard.NotNull(assembly);

        if(string.IsNullOrWhiteSpace(contentType)) {
            throw new ArgumentException("Content type must not be empty.", nameof(contentType));
        }

        var candidates = messageTypes ?? assembly.GetTypes();
        var schemas = candidates
            .Where(IsMessageType)
            .Distinct()
            .OrderBy(static type => type.FullName, StringComparer.Ordinal)
            .Select(type => Create(type, contentType))
            .ToList();

        return new MessageSchemaManifest(MessageSchemaManifest.CurrentSchemaVersion, schemas);
    }

    /// <summary>Creates one message schema.</summary>
    /// <param name="messageType">The message type.</param>
    /// <param name="contentType">The payload media type.</param>
    /// <returns>The deterministic schema.</returns>
    [RequiresUnreferencedCode("Message schema generation inspects message properties by reflection.")]
    public static MessageSchema Create(Type messageType, string contentType = "application/json") {
        Guard.NotNull(messageType);

        if(!IsMessageType(messageType)) {
            throw new ArgumentException($"Type '{messageType.FullName}' is not a message contract.", nameof(messageType));
        }

        var version = messageType.GetCustomAttribute<MessageVersionAttribute>()?.Version ?? 1;
        var owner = messageType.GetCustomAttribute<MessageSchemaOwnerAttribute>()?.Owner;
        var properties = new List<MessageSchemaProperty>();
        var names = new HashSet<string>(StringComparer.Ordinal);

        foreach(var property in messageType.GetProperties(BindingFlags.Public | BindingFlags.Instance)) {
            if(property.GetMethod?.IsPublic != true || property.GetIndexParameters().Length > 0) {
                continue;
            }

            var ignore = property.GetCustomAttribute<JsonIgnoreAttribute>();
            if(ignore is not null && ignore.Condition != JsonIgnoreCondition.Never) {
                continue;
            }

            var name = property.GetCustomAttribute<JsonPropertyNameAttribute>()?.Name
                ?? JsonNamingPolicy.CamelCase.ConvertName(property.Name);

            if(!names.Add(name)) {
                throw new InvalidOperationException(
                    $"Message '{messageType.FullName}' maps more than one property to the JSON name '{name}'.");
            }

            var (required, nullable) = GetPresence(property);
            var (jsonType, format, itemJsonType, itemFormat, enumValues) = Describe(property.PropertyType);

            properties.Add(new MessageSchemaProperty(
                name,
                jsonType,
                required,
                nullable,
                format,
                itemJsonType,
                itemFormat,
                enumValues,
                property.PropertyType.ToString()));
        }

        properties.Sort(static (left, right) => string.CompareOrdinal(left.Name, right.Name));

        return new MessageSchema(
            messageType.FullName ?? messageType.Name,
            messageType.Name,
            version,
            contentType,
            properties,
            owner);
    }

    private static bool IsMessageType(Type type) {
        if(type.IsInterface || type.IsAbstract || type.IsGenericTypeDefinition) {
            return false;
        }

        if(!type.IsPublic && !type.IsNestedPublic) {
            return false;
        }

        if(type.GetCustomAttribute<CompilerGeneratedAttribute>() is not null) {
            return false;
        }

        return type.GetCustomAttribute<MessageVersionAttribute>() is not null
            || typeof(ICommand).IsAssignableFrom(type)
            || typeof(IEvent).IsAssignableFrom(type)
            || ImplementsOpenGeneric(type, typeof(ICommand<>))
            || ImplementsOpenGeneric(type, typeof(IQuery<>))
            || ImplementsOpenGeneric(type, typeof(IStreamQuery<>));
    }

    private static bool ImplementsOpenGeneric(Type type, Type definition) =>
        type.GetInterfaces().Any(@interface =>
            @interface.IsGenericType && @interface.GetGenericTypeDefinition() == definition);

    private static (bool Required, bool Nullable) GetPresence(PropertyInfo property) {
        var type = property.PropertyType;

        if(type.IsValueType) {
            var nullable = Nullable.GetUnderlyingType(type) is not null;

            return (!nullable, nullable);
        }

        if(property.GetCustomAttribute<JsonRequiredAttribute>() is not null) {
#if NET6_0_OR_GREATER
            var info = new NullabilityInfoContext().Create(property);
            var nullable = info.ReadState != NullabilityState.NotNull || info.WriteState != NullabilityState.NotNull;

            return (true, nullable);
#else
            return (true, true);
#endif
        }

#if NET6_0_OR_GREATER
        var context = new NullabilityInfoContext().Create(property);
        var required = context.ReadState == NullabilityState.NotNull || context.WriteState == NullabilityState.NotNull;
        var isNullable = context.ReadState != NullabilityState.NotNull || context.WriteState != NullabilityState.NotNull;

        return (required, isNullable);
#else
        // Legacy targets do not expose nullable-reference metadata; callers can use [JsonRequired].
        return (false, true);
#endif
    }

    private static (string JsonType, string? Format, string? ItemJsonType, string? ItemFormat, IReadOnlyList<string>? EnumValues) Describe(Type type) {
        var underlying = Nullable.GetUnderlyingType(type) ?? type;

        if(underlying.IsEnum) {
            var numbers = Enum.GetValues(underlying)
                .Cast<object>()
                .Select(static value => Convert.ToInt64(value, CultureInfo.InvariantCulture))
                .ToArray();
            Array.Sort(numbers);
            var values = numbers.Select(static value => value.ToString(CultureInfo.InvariantCulture)).ToArray();

            return (IntegerSchemaType, null, null, null, values);
        }

        if(typeof(JsonNode).IsAssignableFrom(underlying)) {
            return (ObjectSchemaType, null, null, null, null);
        }

        if(_simpleShapes.TryGetValue(underlying, out var shape)) {
            return (shape.JsonType, shape.Format, null, null, null);
        }

        if(TryGetDictionaryValueType(underlying, out var valueType)) {
            var (jsonType, format, _, _, _) = Describe(valueType);

            return ("object", null, jsonType, format, null);
        }

        if(TryGetEnumerableItemType(underlying, out var itemType)) {
            var (jsonType, format, _, _, _) = Describe(itemType);

            return ("array", null, jsonType, format, null);
        }

        return ("object", null, null, null, null);
    }

    private static Dictionary<Type, (string JsonType, string? Format)> CreateSimpleShapes() {
        var shapes = new Dictionary<Type, (string JsonType, string? Format)> {
            [typeof(string)] = (StringSchemaType, null),
            [typeof(char)] = (StringSchemaType, null),
            [typeof(Guid)] = (StringSchemaType, "uuid"),
            [typeof(DateTime)] = (StringSchemaType, "date-time"),
            [typeof(DateTimeOffset)] = (StringSchemaType, "date-time"),
            [typeof(TimeSpan)] = (StringSchemaType, "duration"),
            [typeof(Uri)] = (StringSchemaType, "uri"),
            [typeof(byte[])] = (StringSchemaType, "byte"),
            [typeof(bool)] = (BooleanSchemaType, null),
            [typeof(byte)] = (IntegerSchemaType, Int32Format),
            [typeof(sbyte)] = (IntegerSchemaType, Int32Format),
            [typeof(short)] = (IntegerSchemaType, Int32Format),
            [typeof(ushort)] = (IntegerSchemaType, Int32Format),
            [typeof(int)] = (IntegerSchemaType, Int32Format),
            [typeof(uint)] = (IntegerSchemaType, Int32Format),
            [typeof(long)] = (IntegerSchemaType, Int64Format),
            [typeof(ulong)] = (IntegerSchemaType, Int64Format),
            [typeof(float)] = (NumberSchemaType, FloatFormat),
            [typeof(double)] = (NumberSchemaType, DoubleFormat),
            [typeof(decimal)] = (NumberSchemaType, DecimalFormat),
            [typeof(object)] = (ObjectSchemaType, null),
            [typeof(JsonElement)] = (ObjectSchemaType, null),
            [typeof(JsonDocument)] = (ObjectSchemaType, null),
        };

#if NET6_0_OR_GREATER
        shapes[typeof(DateOnly)] = (StringSchemaType, "date");
        shapes[typeof(TimeOnly)] = (StringSchemaType, "time");
#endif

        return shapes;
    }

    private static bool TryGetDictionaryValueType(Type type, out Type valueType) {
        if(type.IsGenericType) {
            var definition = type.GetGenericTypeDefinition();
            if(definition == typeof(IDictionary<,>) || definition == typeof(IReadOnlyDictionary<,>)) {
                valueType = type.GetGenericArguments()[1];

                return true;
            }
        }

        foreach(var @interface in type.GetInterfaces()) {
            if(!@interface.IsGenericType) {
                continue;
            }

            var definition = @interface.GetGenericTypeDefinition();
            if(definition == typeof(IDictionary<,>) || definition == typeof(IReadOnlyDictionary<,>)) {
                valueType = @interface.GetGenericArguments()[1];

                return true;
            }
        }

        if(typeof(System.Collections.IDictionary).IsAssignableFrom(type)) {
            valueType = typeof(object);

            return true;
        }

        valueType = null!;

        return false;
    }

    private static bool TryGetEnumerableItemType(Type type, out Type itemType) {
        if(type.IsArray) {
            itemType = type.GetElementType()!;

            return true;
        }

        if(type.IsGenericType && type.GetGenericTypeDefinition() == typeof(IEnumerable<>)) {
            itemType = type.GetGenericArguments()[0];

            return true;
        }

        foreach(var @interface in type.GetInterfaces()) {
            if(@interface.IsGenericType && @interface.GetGenericTypeDefinition() == typeof(IEnumerable<>)) {
                itemType = @interface.GetGenericArguments()[0];

                return true;
            }
        }

        itemType = null!;

        return false;
    }
}
