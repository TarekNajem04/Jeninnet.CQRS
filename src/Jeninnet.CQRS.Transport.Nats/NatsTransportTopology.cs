//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//
namespace Jeninnet.CQRS.Transport.Nats;

/// <summary>
/// Derives stable NATS stream, consumer, and dead-letter names from the broker-neutral topology.
/// </summary>
internal static class NatsTransportTopology {
    /// <summary>
    /// Returns a stream name that satisfies the NATS stream-name constraints. Dots, wildcards, and
    /// other separators are replaced with underscores.
    /// </summary>
    public static string StreamName(string subject) =>
        Sanitize(subject, "cqrs-stream");

    /// <summary>Returns the durable consumer name for one handler.</summary>
    public static string ConsumerName(string subject, Type messageType, int handlerIndex) {
        Guard.NotNull(messageType);

        return Sanitize($"{subject}-{messageType.Name}-handler-{handlerIndex}", "cqrs-consumer");
    }

    /// <summary>Returns the dead-letter subject for a source subject.</summary>
    public static string DeadLetterSubject(string subject, string suffix) {
        Guard.NotNullOrWhiteSpace(subject);
        Guard.NotNullOrWhiteSpace(suffix);

        var normalized = suffix.Length > 0 && suffix[0] == '.' ? suffix : $".{suffix}";

        return subject + normalized;
    }

    private static string Sanitize(string value, string fallback) {
        Guard.NotNullOrWhiteSpace(value);

        var builder = new StringBuilder(value.Length);

        foreach(var character in value) {
            builder.Append(character is (>= 'a' and <= 'z') or (>= 'A' and <= 'Z') or (>= '0' and <= '9') or '_' or '-'
                ? character
                : '_');
        }

        var sanitized = builder.ToString().Trim('_');

        return sanitized.Length == 0 ? fallback : sanitized;
    }
}
