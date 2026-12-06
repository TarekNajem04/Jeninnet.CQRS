//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//
namespace Jeninnet.CQRS.Transport.GooglePubSub;

/// <summary>Derives stable Pub/Sub topic and subscription ids from the broker-neutral topology.</summary>
internal static class GooglePubSubTopology {
    private const int MaxTopicIdLength = 200;

    /// <summary>Returns a Pub/Sub-safe topic id.</summary>
    /// <param name="subject">The broker-neutral subject.</param>
    public static string TopicId(string subject) {
        Guard.NotNullOrWhiteSpace(subject);

        var builder = new StringBuilder(subject.Length);

        foreach(var character in subject) {
            if(character is (>= 'a' and <= 'z') or (>= 'A' and <= 'Z') or (>= '0' and <= '9') or '-' or '_' or '.' or '~' or '+' or '%') {
                builder.Append(character);
            } else {
                builder.Append('-');
            }
        }

        if(builder.Length == 0 || builder[0] is not ((>= 'a' and <= 'z') or (>= 'A' and <= 'Z'))) {
            builder.Insert(0, "cqrs-");
        }

        if(builder.Length > MaxTopicIdLength) {
            builder.Length = MaxTopicIdLength;
        }

        return builder.ToString().Trim('.', '-', '_');
    }

    /// <summary>Returns the subscription id for one handler.</summary>
    /// <param name="topicId">The topic id.</param>
    /// <param name="handlerIndex">The zero-based handler index.</param>
    public static string SubscriptionId(string topicId, int handlerIndex) {
        Guard.NotNullOrWhiteSpace(topicId);

        return $"{topicId}-sub-{handlerIndex}";
    }

    /// <summary>Returns the dead-letter topic id for a source topic.</summary>
    /// <param name="topicId">The source topic id.</param>
    /// <param name="suffix">The configured suffix, with or without a leading separator.</param>
    public static string DeadLetterTopicId(string topicId, string suffix) {
        Guard.NotNullOrWhiteSpace(topicId);
        Guard.NotNullOrWhiteSpace(suffix);

        var normalized = suffix[0] is '-' or '_' or '.' ? suffix : $"-{suffix}";

        return topicId + normalized;
    }
}
