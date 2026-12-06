# Deferred and Scheduled Messages

## Problem

Some work must run later (delay, retry window, recurring schedule) without losing the message on restart.

## Packages

- `Jeninnet.CQRS` (deferred/scheduling abstractions and leader contracts)
- `Jeninnet.CQRS.Idempotency.EntityFrameworkCore` (durable deferred store/scheduler and leader row)
- `Jeninnet.CQRS.HealthChecks` (due-backlog and leader-age checks)

## Typical setup

Use the in-memory deferred path for local/dev scenarios. Use EF Core durable deferred delivery/scheduler for restart-safe behavior.

```csharp
builder.Services.AddCqrsEfDeferredDelivery(db => db.UseSqlite("Data Source=app.db"));
```

## Multiple hosts and leader election

Row leases already prevent two workers from firing the same due row: `LeaseDueAsync` claims a row
with a version guard, and completion/re-arm only succeeds for the owner that still holds the
version. Leader election adds a single scanning host and a clear failover owner:

```csharp
builder.Services.AddCqrsEfScheduler(
    db => db.UseSqlite("Data Source=app.db"),
    options => {
        options.LeaderElectionEnabled = true;
        options.LeaderLeaseDuration = TimeSpan.FromSeconds(30);
        options.LeaderScope = "orders";
    });
builder.Services.AddCqrsEfSchedulerLeaderElection();
```

- `LeaderLeaseDuration` must be longer than `PollInterval`. The leader renews on every poll.
- Keep the leader lease above the longest expected batch/publish window; row leases remain the
  final guard if a slow batch outlives the leadership lease.
- `AddCqrsSchedulerLeaderElection()` is process-local and suitable for one host or tests.
  `AddCqrsEfSchedulerLeaderElection()` shares one `SchedulerLeaders` row across hosts.
- Followers skip the due scan. If the leader crashes, another host acquires the expired lease;
  failover is bounded by `LeaderLeaseDuration + PollInterval`.
- Row leases remain the final guard. A crash after the broker accepted a message but before the
  row was completed is still at-least-once; make consumers idempotent.
- Leave `LeaderElectionEnabled` false for the existing single-host behavior; no registration is
  required.

`AddCqrsSchedulerHealthChecks()` adds `scheduler-leader` beside the due-backlog check when a
leader store is registered before the health checks. No leader is degraded, a lease that has not
renewed within `SchedulerHealthOptions.LeaderStaleAfter` (default 90 seconds) is degraded, and an
expired lease is unhealthy. The check reports the owner, renewal time, expiry, and age in its data.

## Verification

- Schedule/defer a message.
- Restart the process before due time.
- Confirm the message executes after restart when due.

## Limits and notes

- Command type resolution must be stable for durable replay.
- Use claim-check for large payloads where configured.
- Recurring schedules need explicit timezone/overlap rules.
- The in-memory leader store is not a distributed lock; use the EF leader store for multiple
  hosts.
- Leader election is advisory for scan ownership. Exactly-once delivery is not promised; a crash
  after the broker accepted a message remains at-least-once.

## Links

- [Core package](../packages/jeninnet-cqrs.md)
- [EF Core durable stores](../packages/jeninnet-cqrs-idempotency-entityframeworkcore.md)
