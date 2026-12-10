//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//
namespace Jeninnet.CQRS.Behaviors;

/// <summary>
/// A pipeline behavior that wraps handler execution in an <see cref="ITransactionScope"/>:
/// the scope begins before the handler runs, commits on success, and rolls back on failure.
/// </summary>
/// <typeparam name="TRequest">The request type.</typeparam>
/// <typeparam name="TResponse">The response type.</typeparam>
/// <remarks>
/// Initializes a new instance with the given transaction scope and optional participants.
/// </remarks>
/// <param name="scope">The transaction scope. Never <see langword="null"/>.</param>
/// <param name="participants">
/// Participants whose side effects follow the transaction outcome (for example the notification
/// outbox). When omitted, the behavior is exactly the historical scope-only behavior.
/// </param>
/// <param name="logger">Optional logger for post-commit participant failures.</param>
public sealed class TransactionBehavior<TRequest, TResponse>(
    ITransactionScope scope,
    IEnumerable<ITransactionParticipant>? participants = null,
    ILogger<TransactionBehavior<TRequest, TResponse>>? logger = null) : IOrderedPipelineBehavior<TRequest, TResponse> {
    private static readonly Action<ILogger, string, Exception?> _participantCommitFailed =
        LoggerMessage.Define<string>(LogLevel.Critical, new EventId(1, "TransactionParticipantCommitFailed"), "Transaction participant '{Participant}' failed after the scope committed. The business transaction is durable; the participant's pending effects may be lost and must be reconciled from logs or store health checks.");

    private readonly ITransactionScope _scope = scope ?? throw new ArgumentNullException(nameof(scope));
    private readonly ITransactionParticipant[] _participants = participants?.ToArray() ?? [];
    private readonly ILogger<TransactionBehavior<TRequest, TResponse>>? _logger = logger;

    /// <inheritdoc />
    /// <remarks>
    /// Runs innermost among the built-in behaviors so validation, caching, and idempotency
    /// stay outside the transaction; user behaviors (<see cref="PipelineOrder.CUSTOM"/>) run
    /// outside it as well.
    /// </remarks>
    int IOrderedPipelineBehavior<TRequest, TResponse>.Order => PipelineOrder.TRANSACTION;

    /// <inheritdoc />
    public async Task<TResponse> HandleAsync(TRequest request, Func<TRequest, CancellationToken, Task<TResponse>> next, CancellationToken cancellationToken) {
        var scopeCommitted = false;
        var participantsStarted = 0;
        var participantsCommitted = new bool[_participants.Length];

        try {
            await _scope.BeginAsync(cancellationToken).ConfigureAwait(false);
            await BeginParticipantsAsync(started => participantsStarted = started, cancellationToken).ConfigureAwait(false);

            var response = await next(request, cancellationToken).ConfigureAwait(false);
            await _scope.CommitAsync(cancellationToken).ConfigureAwait(false);
            scopeCommitted = true;

            await CommitParticipantsAsync(participantsCommitted, cancellationToken).ConfigureAwait(false);

            return response;
        }
        catch {
            // The original exception is what the caller must see. Cleanup uses CancellationToken.None
            // so a cancelled request still rolls back the scope and every attempted participant.
            if(!scopeCommitted) {
                await RollbackScopeAsync().ConfigureAwait(false);
                await RollbackParticipantsAsync(participantsStarted, participantsCommitted).ConfigureAwait(false);
            }

            throw;
        }
    }

    private async Task BeginParticipantsAsync(Action<int> markStarted, CancellationToken cancellationToken) {
        for(var index = 0; index < _participants.Length; index++) {
            // Count the attempt before the call: a participant that throws during BeginAsync
            // may already hold partial state and must still receive RollbackAsync.
            markStarted(index + 1);
            await _participants[index].BeginAsync(cancellationToken).ConfigureAwait(false);
        }
    }

    private async Task CommitParticipantsAsync(bool[] participantsCommitted, CancellationToken cancellationToken) {
        // Participants observe a successful commit only: publishing before this point could
        // expose a notification whose database writes the scope later rolled back. A failure
        // here is post-commit: the business work is durable, so the caller must not be told
        // the request failed and invited to retry it. The failure is logged for reconciliation.
        for(var index = 0; index < _participants.Length; index++) {
            try {
                await _participants[index].CommitAsync(cancellationToken).ConfigureAwait(false);
                participantsCommitted[index] = true;
            }
            catch(Exception exception) {
                if(_logger is not null) {
                    _participantCommitFailed(_logger, _participants[index].GetType().Name, exception);
                }
            }
        }
    }

    private async Task RollbackScopeAsync() {
        try {
            await _scope.RollbackAsync(CancellationToken.None).ConfigureAwait(false);
        }
        catch {
            // Intentionally ignored: the original failure takes precedence.
        }
    }

    private async Task RollbackParticipantsAsync(int participantsStarted, bool[] participantsCommitted) {
        // After a commit the scope is durable; rolling a participant back could compensate
        // work that already happened. Only pre-commit failures roll participants back.
        for(var index = 0; index < participantsStarted; index++) {
            if(participantsCommitted[index]) {
                continue;
            }

            try {
                await _participants[index].RollbackAsync(CancellationToken.None).ConfigureAwait(false);
            }
            catch {
                // Intentionally ignored: the original failure takes precedence.
            }
        }
    }
}
