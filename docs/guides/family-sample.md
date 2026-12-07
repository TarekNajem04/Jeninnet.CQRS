# Jeninnet family sample

## Problem

Seeing one package work is useful; seeing five released packages compose without copying a deep
showcase is how the family story becomes credible. The family sample is deliberately broad and
small:

- **CQRS** dispatches a command and a query.
- **Validation** rejects an invalid greeting before localization runs.
- **Localization** resolves the greeting from culture JSON files.
- **FileQuery** discovers those JSON files deterministically.
- **Assertions** fails the sample when any result drifts.

It is not a second Validation × CQRS showcase and it does not replace the focused package guides.

## Packages and pins

The sample is in
[`samples/Jeninnet.CQRS.Sample.Family`](https://github.com/TarekNajem04/Jeninnet.CQRS/tree/main/samples/Jeninnet.CQRS.Sample.Family)
and restores from NuGet only; it has no `ProjectReference` entries.

| Package | Version | Role |
|---|---|---|
| `Jeninnet.CQRS` | `1.0.0-preview.1` | broker, command/query dispatch, reflection registration |
| `Jeninnet.Validation` | `1.0.0-preview.4` | command validator |
| `Jeninnet.Localization.Core` | `1.0.0` | message localizer |
| `Jeninnet.Localization.Providers.Json` | `1.0.0` | culture JSON provider |
| `Jeninnet.FileQuery` | `2.0.0` | localization-file discovery |
| `Jeninnet.Assertions` | `1.2.0` | smoke assertions |

The pins are exact. `Jeninnet.CQRS` `1.0.0-preview.1` is the latest published NuGet package;
`1.0.0-preview.2` is the current source preview and is published by the final release gate. The
sample intentionally does not use the repository's project references. Update the sample and this
table together when the family release line moves.

## Flow

1. `CreateGreetingCommand` travels through `ICqrsBroker`.
2. `CreateGreetingCommandValidator` enforces a non-empty name, length limits, and the supported
   cultures (`en`, `ar`).
3. `IMessageLocalizer` resolves `Greeting` from `content/Localization/{culture}.json`.
4. `GetFamilyContentQuery` uses FileQuery to enumerate the same JSON files and returns the
   discovered cultures.
5. Assertions verify the English and Arabic messages differ, the invalid command is rejected, and
   FileQuery found both files.

The sample uses a manual validator call in the handler instead of the CQRS validation behavior.
That keeps the family story shallow and leaves the deep pipeline, ProblemDetails, OpenAPI, and
client-rule proof to the [Validation showcase](validation.md#runnable-showcase).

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

The sample exits non-zero when an assertion fails, so CI can run it as a smoke test.

## Boundaries

- **No project references.** The sample proves the released package surface, not the repository
  build graph.
- **Reflection registration.** The published CQRS preview uses `AddCqrsByReflection()`; this is
  not the NativeAOT path. Use a matching source-generated `AddCqrs()` release for a trimmed host.
  FileQuery and the JSON localization provider remain reflection-free on their runtime paths.
- **Breadth, not depth.** The validation pipeline, ProblemDetails, OpenAPI, client rules, and
  transport contracts stay in their focused guides.
- **No new runtime dependency.** The sample composes existing packages; the CQRS core does not
  reference Assertions, Validation, Localization, or FileQuery.

## Links

- [Sample README](https://github.com/TarekNajem04/Jeninnet.CQRS/tree/main/samples/Jeninnet.CQRS.Sample.Family)
- [Jeninnet.Assertions](https://github.com/TarekNajem04/Jeninnet.Assertions)
- [Jeninnet.Validation](https://github.com/TarekNajem04/Jeninnet.Validation)
- [Jeninnet.Localization](https://github.com/TarekNajem04/Jeninnet.Localization)
- [Jeninnet.FileQuery](https://github.com/TarekNajem04/Jeninnet.FileQuery)
- [Validation guide](validation.md)
- [Testing guide](testing.md)
