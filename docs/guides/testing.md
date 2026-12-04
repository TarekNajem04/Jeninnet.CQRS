# Testing

## Problem

Prove message flow and handler behavior without fragile infrastructure-heavy tests for every case.

## Package

- `Jeninnet.CQRS.Testing`

## Typical setup

```powershell
dotnet add package Jeninnet.CQRS.Testing --version 1.0.0-preview.2
```

Use `TestCqrsBroker` to wrap the real broker and assert dispatched/published messages. Use spies/behavior logs for pipeline traversal.

## Example

```csharp
var broker = new TestCqrsBroker(provider.GetRequiredService<ICqrsBroker>());
await broker.DispatchAsync(new CreateOrder("O-1"), TestContext.CancellationToken);
broker.ShouldHaveDispatched<CreateOrder>(c => c.Id == "O-1");
```

## Verification

- Assert expected messages were dispatched/published.
- Assert no unexpected side-channel message was emitted.
- Keep provider integration tests for real broker/store behavior.

## Limits and notes

- Test broker assertions do not replace integration tests for transports/stores.
- Docker-backed integration tests may be inconclusive when Docker is unavailable.

## Links

- [Jeninnet.CQRS.Testing](../packages/jeninnet-cqrs-testing.md)
- [Shared transport contracts](https://github.com/TarekNajem04/Jeninnet.CQRS/tree/main/tests/shared/Jeninnet.CQRS.Transport.Contracts)
