//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//
namespace Jeninnet.CQRS.Transport.Redis;

/// <summary>The action to take after a failed Redis Streams delivery.</summary>
internal enum RedisDeliveryAction {
    /// <summary>Leave the entry pending so recovery can claim it later.</summary>
    Retry = 0,

    /// <summary>Write the entry to the dead-letter stream and acknowledge it.</summary>
    DeadLetter = 1,
}

/// <summary>Pure delivery-attempt and dead-letter decision used by the consumer loop.</summary>
internal static class RedisDeliveryPolicy {
    /// <summary>
    /// Returns the one-based handler attempt from the Redis pending delivery count. New entries
    /// report a pending count of one; each claim increments it.
    /// </summary>
    /// <param name="pendingDeliveryCount">The XPENDING delivery count.</param>
    /// <returns>The one-based attempt number.</returns>
    public static int Attempt(int pendingDeliveryCount) =>
        pendingDeliveryCount < 1 ? 1 : pendingDeliveryCount;

    /// <summary>
    /// Chooses whether a failed attempt is retried or dead-lettered.
    /// </summary>
    /// <param name="deliveryAttempt">The one-based attempt number.</param>
    /// <param name="maxDeliveryAttempts">The configured attempt limit.</param>
    /// <param name="deadLetterEnabled">Whether the dead-letter stream is enabled.</param>
    /// <returns>The action for the failed delivery.</returns>
    public static RedisDeliveryAction Decide(int deliveryAttempt, int maxDeliveryAttempts, bool deadLetterEnabled) =>
        deadLetterEnabled && deliveryAttempt >= maxDeliveryAttempts
            ? RedisDeliveryAction.DeadLetter
            : RedisDeliveryAction.Retry;
}
