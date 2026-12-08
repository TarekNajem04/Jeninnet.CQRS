//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//
namespace Jeninnet.CQRS.Transport.Contracts;

/// <summary>
/// Completion fault seam used by the contract suite: the first completion attempt for each message
/// fails, later attempts succeed, so the transport must redeliver an already-handled message.
/// </summary>
public sealed class FailOnceCompletionFaults : ITransportFaultInjector {
    private readonly System.Collections.Concurrent.ConcurrentDictionary<string, int> _attempts = new(StringComparer.Ordinal);

    /// <inheritdoc />
    public bool ShouldFailCompletion(string messageId) =>
        _attempts.AddOrUpdate(messageId, 1, static (_, previous) => previous + 1) == 1;
}
