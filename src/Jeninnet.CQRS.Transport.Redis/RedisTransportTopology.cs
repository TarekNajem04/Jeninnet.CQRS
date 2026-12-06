//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//
namespace Jeninnet.CQRS.Transport.Redis;

/// <summary>Derives stable Redis stream, consumer-group, and dead-letter names.</summary>
internal static class RedisTransportTopology {
    /// <summary>Returns the consumer group for one handler index in a stream.</summary>
    /// <param name="stream">The stream key.</param>
    /// <param name="handlerIndex">The zero-based handler index.</param>
    public static string ConsumerGroup(string stream, int handlerIndex) {
        Guard.NotNullOrWhiteSpace(stream);

        return $"{stream}:cg:{handlerIndex}";
    }

    /// <summary>Returns the dead-letter stream for a source stream.</summary>
    /// <param name="stream">The source stream key.</param>
    /// <param name="suffix">The configured suffix, with or without a leading dot.</param>
    public static string DeadLetterStream(string stream, string suffix) {
        Guard.NotNullOrWhiteSpace(stream);
        Guard.NotNullOrWhiteSpace(suffix);

        var normalized = suffix[0] == '.' ? suffix : $".{suffix}";

        return stream + normalized;
    }
}
