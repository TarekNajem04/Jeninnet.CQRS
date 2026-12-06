# Message schema registry

## Problem

A message contract is a public API. Renaming a property, removing an enum value, or making an
optional field required breaks consumers even when the application still compiles. Without a
committed schema and a compatibility gate, the first signal is a production deserialization
failure.

## Packages

- `Jeninnet.CQRS.Contracts` — `[MessageVersion]`, `[MessageSchemaOwner]`, and the manifest model.
- `Jeninnet.CQRS.Diagnostics` — reflection-based generator, JSON Schema/OpenAPI export, and the
  compatibility checker.
- `Jeninnet.CQRS.Cli` — `schema export` and `schema check`.

## Declare the contract

```csharp
[MessageVersion(2)]
[MessageSchemaOwner("orders-team")]
public sealed record OrderPlaced(
    Guid OrderId,
    decimal Amount,
    string? Note,
    IReadOnlyList<string> Tags,
    OrderPriority Priority);
```

`[MessageVersion]` is the schema version. It defaults to 1 and is metadata; the serialized payload
does not change because of the attribute. `[MessageSchemaOwner]` records the team that reviews
changes and appears in the manifest.

## Generate the manifest

```bash
jeninnet-cqrs schema export --assembly path/to/App.dll --output contracts/schema.json
jeninnet-cqrs schema export --assembly path/to/App.dll --format json-schema --output contracts/messages.schema.json
jeninnet-cqrs schema export --assembly path/to/App.dll --format openapi --output contracts/openapi.json
```

- `manifest` is the committed baseline used by the checker.
- `json-schema` is one JSON Schema 2020-12 document with a definition per message.
- `openapi` is an OpenAPI 3.1 document with the same definitions under `components.schemas`.

The manifest is deterministic: messages are ordered by full type name, properties by JSON name,
null values are omitted, and line endings are `LF`. It contains no timestamps, machine paths, or
payloads. `--type OrderPlaced` narrows the export to one message.

## Check compatibility

```bash
jeninnet-cqrs schema check --assembly path/to/App.dll --baseline contracts/schema.json
```

The command exits `0` when the current assembly is compatible and `1` when a breaking change is
found. `--json` emits a stable report with `compatible`, `breaking`, `compatibleChanges`, and
`warnings`.

### CI gate

```bash
jeninnet-cqrs schema export --assembly path/to/App.dll --output artifacts/schema.json
jeninnet-cqrs schema check --assembly path/to/App.dll --baseline contracts/schema.json --json
```

Commit the baseline under `contracts/`; keep the generated copy in the build artifacts. A pull
request that changes a contract must either remain compatible or include the owner-approved version
bump and baseline update.

### Rules at the same message version

| Change | Result |
|---|---|
| Add an optional or nullable property | Compatible |
| Add a required, non-nullable property | Breaking |
| Remove a property | Breaking |
| Make an optional property required | Breaking |
| Make a nullable property non-nullable | Breaking |
| Change the JSON type, format, array item, or map value | Breaking |
| Remove an enum value | Breaking |
| Add an enum value | Compatible |
| Add a message | Compatible |
| Remove a message | Breaking |
| Change the content type | Breaking |
| Bump `[MessageVersion]` | Allowed for breaking property changes; reported as a warning and reviewed |

A version bump is the explicit review point for a breaking change. The checker does not silently
accept a change at the same version; it also does not hide a change behind a bump.

## Ownership and review policy

1. Every message has an owner declared with `[MessageSchemaOwner]`.
2. The baseline manifest is committed with the contracts and reviewed like code.
3. CI runs `schema export` against the built assembly and `schema check` against the baseline.
4. A breaking change requires the owner's review, a `[MessageVersion]` bump, an upcaster or
   consumer migration plan, and the baseline update in the same pull request.
5. The checker is the gate. No hosted registry service is required.

## Limits

- Properties are described by their JSON shape. Nested complex types are exported as `object`;
  declare a separate message or upcaster when the nested shape needs its own compatibility gate.
- Nullability uses nullable-reference metadata on modern targets. Use `[JsonRequired]` when nullable
  annotations are disabled.
- Enums are described as integer values by default, matching the web JSON defaults. String enums
  need their own serializer policy and are not inferred.
- Only JSON payloads are described. MessagePack, Newtonsoft.Json, and custom serializers need their
  own schema story.
- Schema generation uses reflection and is a build-time tool; it is not part of the AOT runtime
  path.

## Links

- [Message upcasting](message-upcasting.md)
- [CLI](../packages/jeninnet-cqrs-cli.md)
- [Contracts](../packages/jeninnet-cqrs-contracts.md)
- [Diagnostics](../packages/jeninnet-cqrs-diagnostics.md)
