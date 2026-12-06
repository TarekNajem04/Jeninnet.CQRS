//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//
namespace Jeninnet.CQRS.Transport.Nats;

/// <summary>The action to take after a handler failure.</summary>
internal enum NatsDeliveryAction {
    /// <summary>Keep the message unacknowledged and redeliver it after the configured delay.</summary>
    Nak = 0,

    /// <summary>Publish the message to the dead-letter subject and terminate the original delivery.</summary>
    DeadLetter = 1,
}

/// <summary>Pure redelivery/dead-letter decision used by the consumer loop.</summary>
internal static class NatsDeliveryPolicy {
    /// <summary>
    /// Chooses whether a failed delivery is retried or dead-lettered. Delivery attempts are
    /// one-based as reported by the JetStream message metadata.
    /// </summary>
    /// <param name="deliveryAttempt">The current delivery attempt.</param>
    /// <param name="maxDeliveryAttempts">The configured attempt limit.</param>
    /// <param name="deadLetterEnabled">Whether a dead-letter subject is enabled.</param>
    /// <returns>The action for the delivery.</returns>
    public static NatsDeliveryAction Decide(int deliveryAttempt, int maxDeliveryAttempts, bool deadLetterEnabled) =>
        deadLetterEnabled && deliveryAttempt >= maxDeliveryAttempts
            ? NatsDeliveryAction.DeadLetter
            : NatsDeliveryAction.Nak;
}
