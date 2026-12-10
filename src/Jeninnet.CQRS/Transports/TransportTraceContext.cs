//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//
namespace Jeninnet.CQRS.Transports;

/// <summary>
/// W3C Trace Context propagation for transport envelopes and durable message rows.
/// </summary>
/// <remarks>
/// Outgoing headers are written by <see cref="Inject"/> from the current <see cref="Activity"/>.
/// The receive pipeline restores the remote parent before invoking a consumer, so producer and
/// consumer spans share one trace. <see cref="Capture"/> and <see cref="Decode"/> are the durable
/// seam used by the outbox, deferred delivery, dead letters, and the scheduler.
/// </remarks>
public static class TransportTraceContext {
    /// <summary>Gets the maximum accepted or emitted W3C baggage length.</summary>
    public const int MaxBaggageLength = 8192;

    /// <summary>Gets the maximum accepted or emitted <c>tracestate</c> length.</summary>
    public const int MaxTraceStateLength = 512;

    private const int MaxTraceParentLength = 256;
    private const int MaxEncodedLength = 8192;

    /// <summary>
    /// Writes <c>traceparent</c>, <c>tracestate</c>, and <c>baggage</c> for
    /// <paramref name="activity"/> when they are missing. An explicit caller-supplied
    /// <c>traceparent</c> always wins, which lets a relay preserve the producer context.
    /// </summary>
    /// <param name="headers">The mutable envelope headers.</param>
    /// <param name="activity">The activity to propagate; defaults to <see cref="Activity.Current"/>.</param>
    public static void Inject(IDictionary<string, string> headers, Activity? activity = null) {
        Guard.NotNull(headers);

        if(headers.TryGetValue(TransportHeaders.TraceParent, out var existingTraceParent) &&
           !StringCompat.IsNullOrWhiteSpace(existingTraceParent)) {
            return;
        }

        headers.Remove(TransportHeaders.TraceParent);

        var current = activity ?? Activity.Current;

        if(current is null || current.IdFormat is not ActivityIdFormat.W3C) {
            return;
        }

        var traceParent = current.Id;

        if(StringCompat.IsNullOrWhiteSpace(traceParent) ||
           traceParent.Length > MaxTraceParentLength ||
           ContainsControlCharacter(traceParent) ||
           traceParent.StartsWith("00-00000000000000000000000000000000-", StringComparison.Ordinal)) {
            return;
        }

        // Activity.Id is the exact W3C traceparent, including the sampled/debug flags.
        headers[TransportHeaders.TraceParent] = traceParent;

        var traceState = current.TraceStateString;

        if(!StringCompat.IsNullOrWhiteSpace(traceState) &&
           traceState.Length <= MaxTraceStateLength &&
           !ContainsControlCharacter(traceState)) {
            headers[TransportHeaders.TraceState] = traceState;
        } else {
            // A stale tracestate must not travel with a new traceparent.
            headers.Remove(TransportHeaders.TraceState);
        }

        var baggage = FormatBaggage(current.Baggage);

        if(baggage is not null) {
            headers[TransportHeaders.Baggage] = baggage;
        }
    }

    /// <summary>
    /// Captures the current activity's W3C context into the durable encoded shape used by
    /// outbox, deferred, dead-letter, and scheduler rows. Returns <see langword="null"/> when no
    /// W3C activity is current.
    /// </summary>
    public static string? Capture() {
        var headers = new Dictionary<string, string>(3, StringComparer.Ordinal);
        Inject(headers);

        return headers.Count is 0 ? null : Encode(headers);
    }

    /// <summary>
    /// Encodes only the known trace headers as a compact, trim-safe <c>name=value</c> list.
    /// Malformed input is ignored; the result is <see langword="null"/> when no valid header
    /// remains.
    /// </summary>
    /// <param name="headers">The envelope headers.</param>
    public static string? Encode(IReadOnlyDictionary<string, string>? headers) {
        if(headers is null) {
            return null;
        }

        var encoded = BuildEncoded(headers, includeBaggage: true);

        if(encoded is null || encoded.Length <= MaxEncodedLength) {
            return encoded;
        }

        // Keep the trace identity even when an oversized baggage header would not fit.
        return BuildEncoded(headers, includeBaggage: false);
    }

    /// <summary>
    /// Decodes the durable shape produced by <see cref="Encode"/>. Unknown, malformed, or
    /// missing input yields <see langword="null"/>; propagation never fails a message.
    /// </summary>
    /// <param name="encoded">The persisted trace context.</param>
    public static IReadOnlyDictionary<string, string>? Decode(string? encoded) {
        if(StringCompat.IsNullOrWhiteSpace(encoded)) {
            return null;
        }

        var decoded = new Dictionary<string, string>(3, StringComparer.Ordinal);

        foreach(var line in encoded.Split('\n')) {
            var separator = line.IndexOf('=');

            if(separator <= 0) {
                continue;
            }

            var name = CanonicalName(line.Substring(0, separator));

            if(name is null ||
               (string.Equals(name, TransportHeaders.Baggage, StringComparison.Ordinal) && line.Length > MaxEncodedLength)) {
                continue;
            }

            try {
#if NETSTANDARD2_0 || NET462
                var value = Uri.UnescapeDataString(line.Substring(separator + 1));
#else
                var value = Uri.UnescapeDataString(line.AsSpan(separator + 1));
#endif

                if(!StringCompat.IsNullOrWhiteSpace(value) && !ContainsControlCharacter(value)) {
                    decoded[name] = value;
                }
            }
            catch(UriFormatException) {
                // Ignore one malformed value and keep the rest of the context.
            }
        }

        return decoded.Count is 0 ? null : decoded;
    }

    /// <summary>
    /// Parses the remote parent carried by <paramref name="headers"/>. Missing, oversized, or
    /// malformed values return <see langword="false"/> and leave <paramref name="parent"/> at
    /// <see langword="default"/>.
    /// </summary>
    /// <param name="headers">The envelope headers.</param>
    /// <param name="parent">The parsed remote parent when the method returns <see langword="true"/>.</param>
    public static bool TryGetParent(IReadOnlyDictionary<string, string>? headers, out ActivityContext parent) {
        parent = default;

        if(headers is null ||
           !headers.TryGetValue(TransportHeaders.TraceParent, out var traceParent) ||
           StringCompat.IsNullOrWhiteSpace(traceParent) ||
           traceParent.Length > MaxTraceParentLength ||
           ContainsControlCharacter(traceParent)) {
            return false;
        }

        headers.TryGetValue(TransportHeaders.TraceState, out var traceState);

        if(traceState is not null &&
           (traceState.Length > MaxTraceStateLength || ContainsControlCharacter(traceState))) {
            return false;
        }

        return ActivityContext.TryParse(traceParent, traceState, isRemote: true, out parent);
    }

    /// <summary>
    /// Enumerates the W3C baggage members carried by <paramref name="headers"/>. Invalid
    /// members are skipped individually; a malformed header never blocks message handling.
    /// </summary>
    /// <param name="headers">The envelope headers.</param>
    public static IReadOnlyList<KeyValuePair<string, string>> EnumerateBaggage(IReadOnlyDictionary<string, string>? headers) {
        var members = new List<KeyValuePair<string, string>>();

        if(headers is null ||
           !headers.TryGetValue(TransportHeaders.Baggage, out var baggage) ||
           StringCompat.IsNullOrWhiteSpace(baggage) ||
           baggage.Length > MaxBaggageLength ||
           ContainsControlCharacter(baggage)) {
            return members;
        }

        foreach(var member in baggage.Split(',')) {
            if(TryParseBaggageMember(member, out var parsed)) {
                members.Add(parsed);
            }
        }

        return members;
    }

    private static bool TryParseBaggageMember(string member, out KeyValuePair<string, string> parsed) {
        parsed = default;

        var trimmed = member.Trim();
        if(trimmed.Length is 0) {
            return false;
        }

        var separator = trimmed.IndexOf('=');
        if(separator <= 0) {
            return false;
        }

        var key = trimmed.Substring(0, separator).Trim();
        if(key.Length is 0) {
            return false;
        }

        var value = trimmed.Substring(separator + 1).Trim();
        var last = value.Length - 1;

        if(value.Length >= 2 && value[0] is '"' && value[last] is '"') {
            value = value.Substring(1, value.Length - 2);
        }

        if(HasInvalidPercentEncoding(key) || HasInvalidPercentEncoding(value)) {
            return false;
        }

        try {
            parsed = new(key, Uri.UnescapeDataString(value));

            return true;
        }
        catch(UriFormatException) {
            // Ignore one malformed member and keep the rest of the baggage.
            return false;
        }
    }

    /// <summary>Returns whether <paramref name="name"/> is one of the W3C trace headers.</summary>
    /// <param name="name">The header name.</param>
    public static bool IsTraceHeader(string? name) => CanonicalName(name) is not null;

    /// <summary>
    /// Returns the canonical lowercase name for a W3C trace header, or <see langword="null"/>
    /// when the name is not one of <c>traceparent</c>, <c>tracestate</c>, or <c>baggage</c>.
    /// </summary>
    /// <param name="name">The case-insensitive header name.</param>
    public static string? CanonicalHeaderName(string? name) => CanonicalName(name);

    private static string? CanonicalName(string? name) {
        if(StringCompat.IsNullOrWhiteSpace(name)) {
            return null;
        }

        return _traceHeaderNames.FirstOrDefault(candidate =>
            string.Equals(name, candidate, StringComparison.OrdinalIgnoreCase));
    }

    private static string? BuildEncoded(IReadOnlyDictionary<string, string> headers, bool includeBaggage) {
        var parts = new List<string>(3);

        foreach(var name in _traceHeaderNames) {
            if(!includeBaggage && string.Equals(name, TransportHeaders.Baggage, StringComparison.Ordinal)) {
                continue;
            }

            if(!headers.TryGetValue(name, out var value) ||
               StringCompat.IsNullOrWhiteSpace(value) ||
               ContainsControlCharacter(value)) {
                continue;
            }

            try {
                parts.Add($"{name}={Uri.EscapeDataString(value)}");
            }
            catch(UriFormatException) {
                // Ignore one unescapable header and keep the trace identity.
            }
        }

        return parts.Count is 0 ? null : string.Join("\n", parts);
    }

    private static string? FormatBaggage(IEnumerable<KeyValuePair<string, string?>> baggage) {
        var members = new List<string>();

        foreach(var pair in baggage) {
            if(StringCompat.IsNullOrWhiteSpace(pair.Key)) {
                continue;
            }

            try {
                members.Add($"{Uri.EscapeDataString(pair.Key)}={Uri.EscapeDataString(pair.Value ?? string.Empty)}");
            }
            catch(UriFormatException) {
                // Ignore one unescapable member; a bad baggage value must not fail a send.
            }
        }

        if(members.Count is 0) {
            return null;
        }

        var formatted = string.Join(",", members);

        return formatted.Length <= MaxBaggageLength ? formatted : null;
    }

    private static bool ContainsControlCharacter(string value) =>
        value.Any(static character => character < ' ' || character is '\u007F');

    private static bool HasInvalidPercentEncoding(string value) {
        var index = 0;
        while(index < value.Length) {
            if(value[index] is not '%') {
                index++;
                continue;
            }

            if(index + 2 >= value.Length ||
               !IsHex(value[index + 1]) ||
               !IsHex(value[index + 2])) {
                return true;
            }

            index += 3;
        }

        return false;
    }

    private static bool IsHex(char character) =>
        character is (>= '0' and <= '9') or (>= 'A' and <= 'F') or (>= 'a' and <= 'f');

    private static readonly string[] _traceHeaderNames = [
        TransportHeaders.TraceParent,
        TransportHeaders.TraceState,
        TransportHeaders.Baggage,
    ];
}
