//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//
namespace Jeninnet.CQRS.Sagas;

/// <summary>
/// Executes one durable saga effect through the broker or the deferred scheduler. The saga package
/// is outside the NativeAOT certification story, so the two open generic broker methods are closed
/// by reflection from the stored message type. The types are captured from the machine builder at
/// save time, never discovered by scanning.
/// </summary>
internal static class SagaEffectExecutor {
    private static readonly MethodInfo _dispatchVoid = FindGenericMethod(
        typeof(ICommandDispatcher),
        nameof(ICommandDispatcher.DispatchAsync),
        genericArity: 1);

    private static readonly MethodInfo _dispatchResult = FindGenericMethod(
        typeof(ICommandDispatcher),
        nameof(ICommandDispatcher.DispatchAsync),
        genericArity: 2);

    private static readonly MethodInfo _publish = FindGenericMethod(
        typeof(ICqrsBroker),
        nameof(ICqrsBroker.PublishAsync),
        genericArity: 1);

    private static readonly MethodInfo _deferVoid = FindGenericMethod(
        typeof(IDeferredDispatcher),
        nameof(IDeferredDispatcher.DeferAsync),
        genericArity: 1);

    private static readonly MethodInfo _deferResult = FindGenericMethod(
        typeof(IDeferredDispatcher),
        nameof(IDeferredDispatcher.DeferAsync),
        genericArity: 2);

    /// <summary>Dispatches an immediate command or notification effect.</summary>
    /// <param name="effect">The effect to execute.</param>
    /// <param name="services">The scope provider used to resolve the broker.</param>
    /// <param name="cancellationToken">Cancels the dispatch.</param>
    internal static async Task DispatchAsync(SagaEffect effect, IServiceProvider services, CancellationToken cancellationToken) {
        Guard.NotNull(effect);
        Guard.NotNull(services);

        switch(effect.Kind) {
            case SagaEffectKind.Command:
                await AwaitAsync(
                    _dispatchVoid.MakeGenericMethod(effect.MessageType),
                    services.GetRequiredService<ICqrsBroker>(),
                    [effect.Message, cancellationToken]).ConfigureAwait(false);

                return;

            case SagaEffectKind.CommandWithResult:
                await AwaitAsync(
                    _dispatchResult.MakeGenericMethod(effect.MessageType, RequireResultType(effect)),
                    services.GetRequiredService<ICqrsBroker>(),
                    [effect.Message, cancellationToken]).ConfigureAwait(false);

                return;

            case SagaEffectKind.Notification:
                await AwaitAsync(
                    _publish.MakeGenericMethod(effect.MessageType),
                    services.GetRequiredService<ICqrsBroker>(),
                    [effect.Message, cancellationToken]).ConfigureAwait(false);

                return;

            default:
                throw new InvalidOperationException(
                    $"Saga effect kind '{effect.Kind}' must be handed to the deferred scheduler, not dispatched immediately.");
        }
    }

    /// <summary>Hands a scheduled effect to the deferred scheduler.</summary>
    /// <param name="effect">The effect to schedule.</param>
    /// <param name="services">The scope provider used to resolve the deferred dispatcher.</param>
    /// <param name="delay">The remaining delay; zero schedules the next pump pass.</param>
    /// <param name="cancellationToken">Cancels the deferral.</param>
    internal static async Task DeferAsync(SagaEffect effect, IServiceProvider services, TimeSpan delay, CancellationToken cancellationToken) {
        Guard.NotNull(effect);
        Guard.NotNull(services);

        var dispatcher = services.GetRequiredService<IDeferredDispatcher>();
        var remaining = delay < TimeSpan.Zero ? TimeSpan.Zero : delay;

        switch(effect.Kind) {
            case SagaEffectKind.ScheduledCommand:
                await AwaitAsync(
                    _deferVoid.MakeGenericMethod(effect.MessageType),
                    dispatcher,
                    [effect.Message, remaining, cancellationToken]).ConfigureAwait(false);

                return;

            case SagaEffectKind.ScheduledCommandWithResult:
                await AwaitAsync(
                    _deferResult.MakeGenericMethod(effect.MessageType, RequireResultType(effect)),
                    dispatcher,
                    [effect.Message, remaining, cancellationToken]).ConfigureAwait(false);

                return;

            case SagaEffectKind.ScheduledTimeout:
                // Persist the timeout event inside the existing saga timeout command so the deferred
                // store stays serializer-agnostic and old timeout rows keep working.
                var serializer = services.GetRequiredService<IMessageSerializer>();
                var payload = serializer.Serialize(effect.Message, effect.MessageType);
                var timeout = new SagaTimeoutCommand(
                    effect.MessageType.AssemblyQualifiedName ?? effect.MessageType.FullName ?? effect.MessageType.Name,
                    serializer.ContentType,
                    payload);
                await AwaitAsync(
                    _deferVoid.MakeGenericMethod(typeof(SagaTimeoutCommand)),
                    dispatcher,
                    [timeout, remaining, cancellationToken]).ConfigureAwait(false);

                return;

            default:
                throw new InvalidOperationException(
                    $"Saga effect kind '{effect.Kind}' executes immediately and cannot be deferred.");
        }
    }

    private static Type RequireResultType(SagaEffect effect) =>
        effect.ResultType ?? throw new InvalidOperationException(
            $"The saga effect '{effect.MessageType.FullName}' is result-producing but carries no result type.");

    private static MethodInfo FindGenericMethod(Type type, string name, int genericArity) {
        foreach(var method in type.GetMethods()) {
            if(string.Equals(method.Name, name, StringComparison.Ordinal) &&
               method.IsGenericMethodDefinition &&
               method.GetGenericArguments().Length == genericArity) {
                return method;
            }
        }

        throw new InvalidOperationException($"The method '{type.Name}.{name}' with {genericArity} generic parameter(s) was not found.");
    }

    private static async Task AwaitAsync(MethodInfo method, object target, object?[] arguments) {
        Task task;

        try {
            task = (Task)method.Invoke(target, arguments)!;
        }
        catch(TargetInvocationException exception) when(exception.InnerException is not null) {
            // Surface the handler's original exception, not the reflection wrapper, so retry
            // policies and logs see the real failure.
            ExceptionDispatchInfo.Capture(exception.InnerException).Throw();

            throw;
        }

        await task.ConfigureAwait(false);
    }
}
