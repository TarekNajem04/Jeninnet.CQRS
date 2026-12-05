//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//

using System.Text.Json;

namespace Jeninnet.CQRS.Versioning;

/// <summary>
/// Converts one JSON payload from <see cref="FromVersion"/> to <see cref="ToVersion"/>.
/// Upcasters must be deterministic and side-effect free.
/// </summary>
public interface IMessageUpcaster {
    /// <summary>Gets the message type this upcaster handles.</summary>
    Type MessageType { get; }

    /// <summary>Gets the source schema version.</summary>
    int FromVersion { get; }

    /// <summary>Gets the destination schema version; must be greater than <see cref="FromVersion"/>.</summary>
    int ToVersion { get; }

    /// <summary>Upcasts the JSON payload.</summary>
    JsonElement Upcast(JsonElement payload);
}

/// <summary>Strongly typed convenience base for JSON upcasters.</summary>
/// <typeparam name="TMessage">The message type.</typeparam>
public abstract class MessageUpcaster<TMessage> : IMessageUpcaster {
    /// <inheritdoc />
    public Type MessageType => typeof(TMessage);

    /// <inheritdoc />
    public abstract int FromVersion { get; }

    /// <inheritdoc />
    public abstract int ToVersion { get; }

    /// <inheritdoc />
    public abstract JsonElement Upcast(JsonElement payload);
}

/// <summary>Adapts a JSON upcaster to the object-based durable-store upgrader chain.</summary>
public sealed class JsonMessageUpgrader(IMessageUpcaster upcaster) : IMessageUpgrader {
    private static readonly JsonSerializerOptions _options = new(JsonSerializerDefaults.Web);
    private readonly IMessageUpcaster _upcaster = upcaster ?? throw new ArgumentNullException(nameof(upcaster));

    /// <inheritdoc />
    public Type MessageType => _upcaster.MessageType;

    /// <inheritdoc />
    public int FromVersion => _upcaster.FromVersion;

    /// <inheritdoc />
    public int ToVersion => _upcaster.ToVersion;

    /// <inheritdoc />
    public object Upgrade(object message) {
        Guard.NotNull(message);

        var payload = JsonSerializer.SerializeToElement(message, _options);
        var upcasted = _upcaster.Upcast(payload);
        return JsonSerializer.Deserialize(upcasted, _upcaster.MessageType, _options)
            ?? throw new InvalidOperationException($"Upcaster '{_upcaster.GetType().Name}' produced a null payload.");
    }
}
