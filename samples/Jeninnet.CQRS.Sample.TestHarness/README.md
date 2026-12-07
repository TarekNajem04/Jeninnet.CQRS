# Jeninnet.CQRS.Sample.TestHarness

Sample MSTest project for `Jeninnet.CQRS.Testing`.

It shows:

- a handler test using `AddCqrsTestHarness()` and `InvokeAndWaitAsync`;
- cascading dispatch tracking through `Consumed`;
- a saga transition and follow-up assertion through `CreateSagaHarness`;
- a bounded batch consumer registered with `AddCqrsBatchConsumer` and awaited through the handler.

Run:

```bash
dotnet test samples/Jeninnet.CQRS.Sample.TestHarness/Jeninnet.CQRS.Sample.TestHarness.csproj -c Release
```
