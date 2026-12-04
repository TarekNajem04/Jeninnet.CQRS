# Dead Letters

## Problem

A failed message should not disappear silently. Operators need to inspect the failure and decide whether to replay or discard it.

## Packages

- `Jeninnet.CQRS` (dead-letter abstractions)
- `Jeninnet.CQRS.Idempotency.EntityFrameworkCore` (durable dead-letter store)

## Typical setup

Register a dead-letter store. With EF Core durable deferred delivery, the EF dead-letter store is wired as part of the durable setup.

## Verification

- Force a handler failure after retries are exhausted.
- Confirm a dead-letter record is stored with error details.
- Replay the dead letter after fixing the cause.

## Limits and notes

- Replay can execute side effects again; only replay when the operation is safe.
- Retention should be bounded.
- Dead letters are an operational tool, not a normal success path.

## Links

- [Core package](../packages/jeninnet-cqrs.md)
- [EF Core durable stores](../packages/jeninnet-cqrs-idempotency-entityframeworkcore.md)
- [Troubleshooting](troubleshooting.md)
