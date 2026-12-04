# Jeninnet.CQRS.Analyzers

Roslyn compile-time misuse analyzers for Jeninnet.CQRS handlers.

## When to use

- Use this package to catch common CQRS handler misuse at compile time.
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

## Package guide

﻿# Jeninnet.CQRS.Analyzers

Roslyn compile-time misuse analyzers for Jeninnet.CQRS handlers. No code fixes in v1:
every diagnostic names the fix; automatic fixes are deliberately withheld until they can
be proven false-positive-free.

| ID | Severity | Title |
|---|---|---|
| `CQRS0001` | Warning | Duplicate handler: two handlers claim the same message; registration order decides. |
| `CQRS0002` | Warning | `CancellationToken` parameter is never forwarded to the awaited call. |
| `CQRS0003` | Warning | One handler class claims more than one message; split it. |

Only fully-closed handler contracts participate (`ICommandHandler<>`, `ICommandHandler<,>`,
`IQueryHandler<,>`, `INotificationHandler<>` in `Jeninnet.CQRS.Interfaces`). Open-generic
handler bases never report. A parameter literally named `_` opts out of `CQRS0002`.

## Related packages

- None.

## Links

- [Package index](../packages.md)
- [Source](https://github.com/TarekNajem04/Jeninnet.CQRS/tree/main/src/Jeninnet.CQRS.Analyzers)
- [Package README](https://github.com/TarekNajem04/Jeninnet.CQRS/blob/main/src/Jeninnet.CQRS.Analyzers/README.md)
- [API reference](xref:Jeninnet.CQRS)
- [Release notes](../releases/v1.0.0-preview.2.md)
