//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//

namespace Jeninnet.CQRS.Sagas;

/// <summary>
/// Writes one transition, compensation, or fault entry for every observed saga dispatch. The
/// observer is registered by <c>AddCqrsSagaTimeline()</c>; an observer failure is isolated by
/// <see cref="SagaObserverDispatcher"/> and never changes the saga outcome.
/// </summary>
public sealed class SagaTimelineObserver(ISagaTimelineStore store, TimeProvider clock) : ISagaObserver {
    private const int MaxErrorLength = 2048;

    private readonly ISagaTimelineStore _store = store ?? throw new ArgumentNullException(nameof(store));
    private readonly TimeProvider _clock = clock ?? throw new ArgumentNullException(nameof(clock));

    /// <inheritdoc />
    public Task OnSagaEventAsync(SagaObservationContext context, CancellationToken cancellationToken = default) =>
        Task.CompletedTask;

    /// <inheritdoc />
    public async Task OnSagaTransitionAsync(SagaObservationContext context, CancellationToken cancellationToken = default) {
        Guard.NotNull(context);

        if(context.PreviousState is null && context.Status is SagaDispatchStatus.Ignored) {
            return;
        }

        await AppendTransitionAsync(context, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task OnSagaFaultAsync(SagaObservationContext context, Exception error, CancellationToken cancellationToken = default) {
        Guard.NotNull(context);
        Guard.NotNull(error);

        if(context.Status is null && context.PreviousState is null && context.State is null) {
            return;
        }

        if(context.Status is not null && context.State is not null) {
            await AppendTransitionAsync(context, cancellationToken).ConfigureAwait(false);
        }

        await _store.AppendAsync(
            CreateEntry(
                context,
                SagaTimelineKind.Fault,
                errorType: error.GetType().Name,
                errorMessage: Truncate(error.Message)),
            cancellationToken).ConfigureAwait(false);
    }

    private async Task AppendTransitionAsync(SagaObservationContext context, CancellationToken cancellationToken) {
        foreach(var step in context.CompensatedSteps ?? []) {
            await _store.AppendAsync(
                CreateEntry(context, SagaTimelineKind.Compensation, stepId: step),
                cancellationToken).ConfigureAwait(false);
        }

        await _store.AppendAsync(
            CreateEntry(context, SagaTimelineKind.Transition),
            cancellationToken).ConfigureAwait(false);
    }

    private SagaTimelineEntry CreateEntry(
        SagaObservationContext context,
        SagaTimelineKind kind,
        string? stepId = null,
        string? errorType = null,
        string? errorMessage = null) => new(
            context.SagaId,
            StateTypeName(context.StateType),
            _clock.GetUtcNow(),
            kind,
            context.PreviousState,
            context.State,
            context.MessageType.Name,
            context.Status?.ToString(),
            context.Version,
            context.IsTimeout,
            stepId,
            errorType,
            errorMessage);

    private static string StateTypeName(Type stateType) =>
        stateType.AssemblyQualifiedName ?? stateType.FullName ?? stateType.Name;

    private static string Truncate(string value) =>
        value.Length <= MaxErrorLength ? value : value.Substring(0, MaxErrorLength);
}
