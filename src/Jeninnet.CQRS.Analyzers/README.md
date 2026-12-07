# Jeninnet.CQRS.Analyzers

Roslyn compile-time misuse analyzers, migration diagnostics, and MediatR migration code fixes for
`Jeninnet.CQRS`. The package does not reference MediatR, MassTransit, NServiceBus, Rebus, or CAP;
detection is symbol-, namespace-, and signature-based.

## Misuse rules

| ID | Severity | Title |
|---|---|---|
| `CQRS0001` | Warning | Duplicate handler: two handlers claim the same message; registration order decides. |
| `CQRS0002` | Warning | `CancellationToken` parameter is never forwarded to the awaited call. |
| `CQRS0003` | Warning | One handler class claims more than one message; split it. |

Only fully-closed handler contracts participate (`ICommandHandler<>`, `ICommandHandler<,>`,
`IQueryHandler<,>`, `INotificationHandler<>` in `Jeninnet.CQRS.Interfaces`). Open-generic
handler bases never report. A parameter literally named `_` opts out of `CQRS0002`.

## Migration suggestions

| ID | Severity | Detects | Code fix |
|---|---|---|---|
| `CQRS0010` | Info | MediatR requests, handlers, notifications, pipeline behaviors, stream requests | Yes: coherent command/query targets, notification and stream targets, and `Handle` → `HandleAsync`; pipeline behaviors are review-only because their delegate signature differs |
| `CQRS0011` | Info | MassTransit `IConsumer<T>` | No: split transport consumption into `IMessageTransportHandler` and application dispatch |
| `CQRS0012` | Info | MassTransit state machines | No: map to `SagaStateMachine<TState,TEvent>` transitions |
| `CQRS0013` | Info | MassTransit outbox registration calls | No: review notification outbox and transport relay semantics |
| `CQRS0014` | Info | NServiceBus handlers (`IHandleMessages<T>`, `IHandleTimeouts<T>`, `IAmStartedByMessages<T>`) | No: split transport and application handling |
| `CQRS0015` | Info | NServiceBus `Saga<TData>` and `AddSaga<T>` | No: map to `SagaStateMachine<TState,TEvent>` transitions |
| `CQRS0016` | Info | NServiceBus startup hooks | No: move start/stop work to `IHostedService` |
| `CQRS0017` | Info | NServiceBus `EnableOutbox` | No: review notification outbox, relay, and inbox semantics |
| `CQRS0018` | Info | Rebus handlers | No: split transport and application handling |
| `CQRS0019` | Info | Rebus `Saga<TData>`, `IAmInitiatedBy<T>`, and `.Sagas(...)` | No: map to `SagaStateMachine<TState,TEvent>` transitions |
| `CQRS0020` | Info | Rebus `.Outbox(...)` | No: review notification outbox and inbox semantics |
| `CQRS0021` | Info | CAP `ICapSubscribe` and `[CapSubscribe]` | No: move topic binding to `IMessageTransportHandler` |
| `CQRS0022` | Info | CAP `AddCap` | No: review transaction behavior, outbox/inbox, and dashboard |

MediatR request and handler fixes offer both command and query targets because the choice is
semantic; the developer must review it. Pipeline behaviors have a different delegate signature, and
MassTransit/NServiceBus/Rebus/CAP fixes change transport, lifetime, saga, or subscriber structure,
so those are review-only. See the
[MediatR and MassTransit migration guide](https://tareknajem04.github.io/Jeninnet.CQRS/guides/migration-mediatr-masstransit.html)
and the
[NServiceBus, Rebus, and CAP migration guide](https://tareknajem04.github.io/Jeninnet.CQRS/guides/migration-nservicebus-rebus-cap.html).

The diagnostics are `Info` by default. Raise or suppress them per project with `.editorconfig`:

```ini
[*.cs]
dotnet_diagnostic.CQRS0010.severity = warning
```

## Packaging

The analyzer and code-fix provider share one `netstandard2.0` assembly and ship under
`analyzers/dotnet/cs`. The IDE/compiler supplies Roslyn and Workspaces at runtime; they are not
shipped as package dependencies.
