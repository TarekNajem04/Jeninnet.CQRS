# Evolve a message without breaking consumers

## Problem

Renaming a property or changing a message shape breaks old outbox rows, dead letters, and delayed
messages unless the consumer can upgrade the stored JSON before the handler sees it.

## When to add a version

Add `[MessageVersion(n)]` and an upcaster when the stored JSON shape changes in a way that old rows
cannot deserialize into the current contract. Adding an optional property with a default does not
require a version bump.

## Write an upcaster

```csharp
using System.Text.Json;
using Jeninnet.CQRS.Versioning;

public sealed class OrderV1ToV2 : MessageUpcaster<OrderV2> {
    public override int FromVersion => 1;
    public override int ToVersion => 2;

    public override JsonElement Upcast(JsonElement payload) =>
        JsonSerializer.SerializeToElement(new {
            id = payload.GetProperty("id").GetString(),
            status = "new",
        });
}
```

Upcasters must be deterministic and side-effect free. Apply one step per version; never skip a
version.

## Register

```csharp
builder.Services.AddCqrsUpcaster<OrderV1ToV2>();
```

`AddCqrsUpcaster<T>()` also calls `AddCqrsMessageUpgrading()`. Durable stores apply the chain before
rehydrating the message. A missing link fails with `UnknownMessageVersionException` naming the
message type and the versions, so the row lands in the dead-letter path instead of being silently
dropped.

## Check compatibility

```bash
dotnet tool install --global Jeninnet.CQRS.Cli
jeninnet-cqrs upgrade-check --assembly path/to/App.dll
jeninnet-cqrs upgrade-check --assembly path/to/App.dll --json
```

The report lists the current version, every step, missing links, duplicate upcasters, and
non-increasing steps. `--json` includes `schemaVersion: 1`.

The [message schema registry](schema-registry.md) complements this with a committed baseline and a
`schema check` gate, so a wire-shape change is caught before deployment rather than after an
upcaster starts failing.

## Serializer support

The JSON upcaster adapter uses `System.Text.Json` web defaults. Newtonsoft.Json and MessagePack
payloads still use the object-based `IMessageUpgrader` chain; do not assume one JSON shape fits every
wire format. Add serializer-specific round-trip tests when a format carries versioned payloads.

## AOT and trimming

`IMessageUpcaster.Upcast(JsonElement)` itself is allocation-light and reflection-free. The built-in
`JsonMessageUpgrader` adapter uses reflection-based System.Text.Json to bridge to the object-based
durable-store chain; NativeAOT applications should use the object-based `IMessageUpgrader` chain or
provide a source-generated serializer path. `upgrade-check` is a developer tool and may use
reflection to instantiate upcasters.

## Replay testing

1. Write an old-version payload to the outbox or dead-letter store.
2. Replay it and assert the handler received the current contract.
3. Run the replay twice and assert the handler is idempotent.
4. Keep the old fixture in tests until every stored row has been drained.

## Limits

- Upcasting cannot recover fields that were never written.
- A chain can be expensive for large payloads; measure it and avoid repeated serialization.
- Unknown fields are preserved only when the serializer policy allows it.
