# Jeninnet.CQRS.Behaviors

Template project for adding a custom CQRS pipeline behavior to an application. It is not packaged
or included in the solution; copy the shape into the host project and adapt the names.

## Structure

- `Behaviors/` — behavior implementations.
- `Extensions/` — `IServiceCollection` registration helpers.

## Add a behavior

1. Copy the project shape into the host solution and rename it for the behavior's purpose.
2. Implement `IOrderedPipelineBehavior<TRequest, TResponse>` (or `IPipelineBehavior<,>`).
3. Register the behavior in the intended order.
4. Add a focused test that proves ordering, short-circuiting, and failure behavior.

Keep cross-cutting behavior small and single-purpose; domain rules belong in handlers or the domain.
