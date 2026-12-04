# Troubleshooting

## Handler not found

**Symptoms**: dispatch throws handler-not-found / no handler registered.

**Checks**:

- The handler implements the expected CQRS handler interface for the message type.
- The handler is registered (source-generated registration or explicit registration).
- The project references `Jeninnet.CQRS.Generators` when using generated registration.
- The message type dispatched is the same type the handler handles (not a base type mismatch).

## Validation does not run

**Symptoms**: invalid command reaches handler.

**Checks**:

- `Jeninnet.CQRS.Validation` is registered.
- A validator exists for the message type and is registered in DI.
- The result adapter package matches the handler result type.

## Validation runs twice or async validator fails

**Symptoms**: duplicate validation errors, or `AsyncValidatorInvokedSynchronouslyException`.

**Checks**:

- Use the latest `ValidationBehavior` (it executes full `IValidator<T>` contracts once through the async path).
- Do not register the same validator in a way that bypasses the behavior's dedupe expectations; prefer normal DI registration.
- If using result mode, ensure a result mapper is registered for the response type.

## Duplicate handling / retries

**Symptoms**: handler runs more than once.

**Checks**:

- Broker/transport delivery is at-least-once; duplicates are normal unless guarded.
- Enable idempotency/inbox for the operation.
- Ensure the idempotency key is stable and scoped correctly.

## Outbox messages are not published

**Symptoms**: rows stay pending.

**Checks**:

- Outbox relay/worker is registered and running.
- Transport is configured and reachable.
- Dead-letter/error fields show the last failure.
- Message type is resolvable for deserialization.

## EF Core store errors

**Symptoms**: missing table/column or concurrency exceptions.

**Checks**:

- Database schema matches the package version (apply migration/SQL from package README).
- Concurrency conflicts are expected under contention; verify retry/lease settings.
- For SQLite, enable WAL/busy timeout as documented.

## Transport integration tests are inconclusive

**Symptoms**: tests skipped/inconclusive locally.

**Checks**:

- Docker is running (for broker/emulator-backed tests).
- Required ports are free.
- Run the specific test project to see the environment prerequisite message.

## Build fails with analyzer warnings

**Checks**:

- Run `dotnet build Jeninnet.CQRS.slnx -c Release` and read the first warning.
- Fix the root cause; do not suppress analyzer severity unless there is a documented extreme necessity.
- Re-run build and `dotnet format whitespace/style --verify-no-changes`.
