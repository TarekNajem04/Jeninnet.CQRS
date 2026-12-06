# Jeninnet.CQRS.Sample.Family

One runnable application that shows five Jeninnet packages working together:

- **CQRS** dispatches the command and query.
- **Validation** rejects an invalid greeting before localization runs.
- **Localization** resolves the greeting from JSON message files.
- **FileQuery** discovers the localization files that feed the sample.
- **Assertions** verifies the command, query, validation, file-query, and localization results.

This is a breadth sample, not a replacement for the deep
[Validation × CQRS showcase](../Jeninnet.CQRS.Sample.ValidationShowcase/README.md).

## Released package pins

The sample restores from NuGet only; it has no `ProjectReference` entries.

| Package | Version | Role |
|---|---|---|
| `Jeninnet.CQRS` | `1.0.0-preview.1` | broker, command/query dispatch, reflection registration |
| `Jeninnet.Validation` | `1.0.0-preview.4` | command validator |
| `Jeninnet.Localization.Core` | `1.0.0` | message localizer |
| `Jeninnet.Localization.Providers.Json` | `1.0.0` | culture JSON provider |
| `Jeninnet.FileQuery` | `2.0.0` | deterministic localization-file discovery |
| `Jeninnet.Assertions` | `1.2.0` | smoke assertions |

`Jeninnet.CQRS` uses the latest published package. The sample calls
`AddCqrsByReflection()` and intentionally does not use the repository's project references. The
AOT boundary is documented below.

## Run

```bash
dotnet run --project samples/Jeninnet.CQRS.Sample.Family/Jeninnet.CQRS.Sample.Family.csproj -c Release --framework net10.0
```

Expected shape:

```text
=== Jeninnet family sample ===
CQRS command (en): Hello, Ada!
CQRS command (ar): مرحبا، Ada!
Validation rejected the empty name: True
FileQuery found 2 localization file(s).
Localization cultures: ar, en
Assertions verified the command, query, validation, and file-query results.
=== Family sample complete ===
```

## Flow

1. `CreateGreetingCommand` travels through the CQRS broker.
2. `CreateGreetingCommandValidator` enforces a non-empty name, length limits, and the supported
   cultures (`en`, `ar`).
3. `IMessageLocalizer` reads `content/Localization/{culture}.json`.
4. `GetFamilyContentQuery` uses FileQuery to enumerate the same JSON files and returns the
   discovered cultures.
5. Console assertions fail the process when any result drifts.

## AOT and trimming

The published CQRS preview is registered with `AddCqrsByReflection()`, which is not the
NativeAOT path. The localization JSON provider and FileQuery are reflection-free on their
runtime paths; the sample keeps those claims separate. Use the source-generated `AddCqrs()`
registration from a matching release for a trimmed production host.

## Related

- [CQRS sample index](../README.md)
- [Jeninnet.Assertions](https://github.com/TarekNajem04/Jeninnet.Assertions)
- [Jeninnet.Validation](https://github.com/TarekNajem04/Jeninnet.Validation)
- [Jeninnet.Localization](https://github.com/TarekNajem04/Jeninnet.Localization)
- [Jeninnet.FileQuery](https://github.com/TarekNajem04/Jeninnet.FileQuery)
