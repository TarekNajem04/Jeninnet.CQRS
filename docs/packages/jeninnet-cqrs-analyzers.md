# Jeninnet.CQRS.Analyzers

Roslyn compile-time misuse analyzers, migration diagnostics, and MediatR migration code fixes for
`Jeninnet.CQRS` handlers.

## When to use

- Use this package to catch common CQRS handler misuse at compile time.
- Use the migration suggestions when moving a MediatR or MassTransit slice to Jeninnet.CQRS.
- Do not rely on it for runtime validation or business-rule enforcement; it reports diagnostics only.

## Install

```powershell
dotnet add package Jeninnet.CQRS.Analyzers --version 1.0.0-preview.2
```

## Target frameworks

`netstandard2.0`

## Dependencies

Package references:

- `Microsoft.CodeAnalysis.Analyzers`
- `Microsoft.CodeAnalysis.CSharp`
- `Microsoft.CodeAnalysis.CSharp.Workspaces` (code-fix authoring; supplied by the IDE/compiler at runtime)

## Package guide

### Misuse rules

| ID | Severity | Title |
|---|---|---|
| `CQRS0001` | Warning | Duplicate handler: two handlers claim the same message; registration order decides. |
| `CQRS0002` | Warning | `CancellationToken` parameter is never forwarded to the awaited call. |
| `CQRS0003` | Warning | One handler class claims more than one message; split it. |

Only fully-closed handler contracts participate (`ICommandHandler<>`, `ICommandHandler<,>`,
`IQueryHandler<,>`, `INotificationHandler<>` in `Jeninnet.CQRS.Interfaces`). Open-generic
handler bases never report. A parameter literally named `_` opts out of `CQRS0002`.

### Configure severity

```ini
[*.cs]
dotnet_diagnostic.CQRS0001.severity = warning
dotnet_diagnostic.CQRS0010.severity = info
```

### Migration suggestions

| ID | Severity | Detects | Code fix |
|---|---|---|---|
| `CQRS0010` | Info | MediatR requests, handlers, notifications, pipeline behaviors, stream requests | Yes: command/query target, notification/stream target, and `Handle` → `HandleAsync`; pipeline behaviors are review-only |
| `CQRS0011` | Info | MassTransit `IConsumer<T>` | No: split transport consumption from application dispatch |
| `CQRS0012` | Info | MassTransit state machines | No: rebuild as `SagaStateMachine<TState,TEvent>` transitions |
| `CQRS0013` | Info | MassTransit outbox registration calls | No: review notification outbox and transport relay semantics |

Detection is namespace- and symbol-based; the package does not reference MediatR or MassTransit.
The migration diagnostics are `Info` by default; raise or suppress them with `.editorconfig`.
MediatR fixes fully qualify the target contract and offer both command and query choices, so the
semantic choice stays with the developer. Pipeline behaviors, MassTransit consumers/sagas, and
outbox registrations are review-only because their signatures or transport semantics differ.

## Related packages

- [Jeninnet.CQRS](../packages/jeninnet-cqrs.md)

## Links

- [Package index](../packages.md)
- [NuGet package](https://www.nuget.org/packages/Jeninnet.CQRS.Analyzers/)
- [MediatR and MassTransit migration guide](../guides/migration-mediatr-masstransit.md)
- [Source](https://github.com/TarekNajem04/Jeninnet.CQRS/tree/main/src/Jeninnet.CQRS.Analyzers)
- [Package README](https://github.com/TarekNajem04/Jeninnet.CQRS/blob/main/src/Jeninnet.CQRS.Analyzers/README.md)
- [API reference](xref:Jeninnet.CQRS.Analyzers)
- [Release notes](../releases/v1.0.0-preview.2.md)
