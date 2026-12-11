# Outbox and Inbox

## Problem

Publishing or sending messages inside a business transaction can lose messages or emit messages
that should have been rolled back. Consuming messages can also deliver duplicates. The outbox
moves outgoing work past the transaction boundary; the inbox/idempotency stores make duplicate
delivery harmless.

## Packages

- `Jeninnet.CQRS` — outbox/inbox abstractions, command staging, and the relay runtime.
- `Jeninnet.CQRS.Idempotency.EntityFrameworkCore` — durable EF Core stores.

## Pattern

- **Outbox**: stage outgoing notifications and void commands durably, then deliver them
  at-least-once.
- **Inbox**: record processed message ids so duplicate deliveries do not execute the handler again.

## Notification outbox

`AddCqrsNotificationOutbox()` registers the in-memory store, the transaction participant, the
notification publisher decorator, and the retry dispatcher. Replace the store with
`AddCqrsEfNotificationOutbox(...)` for restart safety.

```csharp
builder.Services.AddCqrsTransactionBehavior();
builder.Services.AddCqrsEfNotificationOutbox(
    db => db.UseSqlite("Data Source=idempotency.db"));
```

Inside a command wrapped by the transaction behavior, `INotificationPublisher` queues
notifications. A rollback discards them; a commit stages them. Outside a transaction, the
notification is staged and delivered immediately.

## Transactional command outbox

The same registration exposes `ICommandOutbox`. Stage a void command next to the business writes:

```csharp
public sealed class PlaceOrderHandler(ICommandOutbox outbox) : ICommandHandler<PlaceOrder> {
    public async Task<Unit> HandleAsync(PlaceOrder command, CancellationToken cancellationToken) {
        // business writes happen in the surrounding transaction
        await outbox.StageAsync(
            new ReserveStock(command.OrderId),
            new OutboxCommandOptions {
                DeliveryMode = TransportDeliveryMode.Send,
                MessageVersion = 2,
            },
            cancellationToken);

        return Unit.Value;
    }
}
```

- `TransportDeliveryMode.Send` uses the transport's point-to-point path; `Publish` fans out.
- `MessageVersion` is written to the transport envelope. Set it to the command's declared
  `[MessageVersion]`; the default is 1.
- Only void `ICommand` commands are supported. A durable send cannot return a response, so result
  commands stay on the normal dispatcher path.
- Commands are delivered through the registered `IMessageTransport`. Register an in-memory
  transport for local development or a broker transport for production.

To hand delivery to the broker relay instead of the in-process dispatcher:

```csharp
builder.Services.AddCqrsRabbitMq(...);
builder.Services.AddCqrsOutboxRelay<RabbitMqTransport>(options => {
    options.BatchSize = 32;
    options.MaxAttempts = 10;
});
```

The relay leases rows, honors send/publish, sets the store key as the transport message id, and
completes a row only after the broker accepts it. A lease expiry can redeliver the same row, so
consumers must be idempotent. A poison row moves to `IDeadLetterStore` with its last error.

## Atomic staging with a business transaction

The shipped `IOutboxStore` stages after the surrounding business transaction commits through the
transaction participant. It does **not** enlist in an arbitrary `DbTransaction`; that keeps the
core package provider-neutral and AOT-friendly. Two patterns are supported:

- **Default (recommended for most hosts):** register `AddCqrsTransactionBehavior()` and the
  notification/command outbox. A rollback discards staged work; a commit stages it. The documented
  crash window between the business commit and the durable stage remains (ADR-0017).
- **Strict same-transaction staging:** implement a provider-specific `IOutboxStore` over the same
  table/connection as the business data. For EF Core, keep the business entities and the outbox
  row in one `DbContext` transaction; for ADO.NET, insert both rows through the same
  `DbConnection`/`DbTransaction`. Implement `StageAsync`, `ListAsync`, `CompleteAsync`, and the
  lease methods on that table and register the store as `IOutboxStore`. The core never references
  EF Core or a provider SDK.

The conformance suite in `tests/shared/Jeninnet.CQRS.Outbox.Contracts` is the behavioral contract
a custom store must pass (stage/list/complete, lease exclusivity and expiry, owner checks, retry
backoff, release, versioning, and concurrent peer claims).

## Retention and cleanup

Completed outbox rows can be archived or deleted by the hosted retention sweeper:

```csharp
builder.Services.AddCqrsEfRetention(options => {
    options.DryRun = false;
    options.Policies[RetentionStoreNames.Outbox] = new RetentionPolicy {
        Retention = TimeSpan.FromDays(30),
        Action = RetentionAction.Archive,
    };
});
```

`AddCqrsEfRetention` registers the outbox, inbox, dead-letter, and job adapters; a store without a
policy is never touched, and dry-run is the default. `AddCqrsRetention()` alone registers the
sweeper and lets a custom `IRetentionStore` provide the same contract.

## Guarantees and limits

- **At-least-once, not exactly-once.** The row is staged by the transaction participant after the
  business transaction commits. A crash between the business commit and the durable stage can lose
  that message; once staged, a restart or lease expiry can deliver it again. End-to-end exactly-once
  is not promised; see [ADR-0017](../adr/ADR-0017-at-least-once-delivery.md). This feature does not
  implement a broker transaction protocol.
- **Duplicates are expected.** Use the inbox, idempotency behavior, or an idempotent handler.
  The store key is the relay message id and the stable idempotency key.
- **Ordering is store order, not a broker guarantee.** `StopOnFailure` prevents later rows from
  overtaking a failing head; claiming a leased head can still pause the batch. Per-transport
  ordering rules apply after delivery.
- **Results are unsupported.** Stage a command or publish an event; do not expect a synchronous
  response from the outbox.
- **No credentials in the document/store.** The outbox persists only the message envelope, tenant,
  trace context, delivery mode, and schema version.

## Event-sourcing boundary

Event sourcing is an application/integration boundary, not a first-party feature. The outbox is
delivery staging and the inbox is duplicate suppression; neither is an immutable aggregate event
log. Use Marten, EventStoreDB, or another event store for aggregate persistence and projections, and
publish integration events through the existing transport/outbox pipeline. See
[ADR-0018](../adr/ADR-0018-event-sourcing-boundary.md).

## Durable schema

The EF Core outbox stores commands and notifications in `OutboxNotifications`:

- `DeliveryMode` is `NULL` for notifications (publish) and `0`/`1` for commands.
- `MessageVersion` is the schema version written to the transport envelope.
- `TraceContext`, `ClaimCheckKey`, lease, attempt, and last-error columns are shared.

Existing databases need the `DeliveryMode`, `MessageVersion`, and `TraceContext` columns; see the
[EF Core package guide](../packages/jeninnet-cqrs-idempotency-entityframeworkcore.md).

## Verification

- Force a failure after business commit and confirm the relay delivers later.
- Force a duplicate delivery and confirm the inbox/idempotency store suppresses duplicate work.
- Confirm a poison command reaches the dead-letter store with its error.
- Confirm a restart recovers staged commands and preserves the delivery mode and message version.

## Links

- [Core package](../packages/jeninnet-cqrs.md)
- [EF Core durable stores](../packages/jeninnet-cqrs-idempotency-entityframeworkcore.md)
- [Idempotency](idempotency.md)
- [Dead letters](dead-letters.md)
- [Payload encryption](encryption.md)
- [NServiceBus, Rebus, and CAP migration guide](migration-nservicebus-rebus-cap.md)
- [Troubleshooting](troubleshooting.md)
