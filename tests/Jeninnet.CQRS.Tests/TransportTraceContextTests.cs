//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//
namespace Jeninnet.CQRS.Tests;

/// <summary>
/// Unit tests for the W3C trace-context contract: capture, injection, parsing, baggage limits,
/// and tolerance of malformed headers.
/// </summary>
[TestClass]
[DoNotParallelize]
public sealed class TransportTraceContextTests {
    private const string SourceName = "Jeninnet.CQRS.Tests.TraceContext";

    [TestMethod]
    public void Capture_AndDecode_RoundTripsTraceAndBaggage() {
        // Arrange
        using var source = new ActivitySource(SourceName);
        using var listener = Listen(SourceName);
        using var activity = source.StartActivity("producer")!;
        activity.SetBaggage("tenant", "acme");
        activity.SetBaggage("note", "hello world");

        // Act
        var encoded = TransportTraceContext.Capture();
        var headers = TransportTraceContext.Decode(encoded);

        // Assert
        MSTestAssertions.That(() => encoded.Should().NotBeNull());
        MSTestAssertions.That(() => headers.Should().NotBeNull());
        MSTestAssertions.That(() => headers![TransportHeaders.TraceParent].Should().Be(activity.Id));

        var hasParent = TransportTraceContext.TryGetParent(headers, out var parent);
        MSTestAssertions.That(() => hasParent.Should().BeTrue());
        MSTestAssertions.That(() => parent.TraceId.Should().Be(activity.TraceId));
        MSTestAssertions.That(() => parent.SpanId.Should().Be(activity.SpanId));
        MSTestAssertions.That(() => parent.IsRemote.Should().BeTrue());

        var baggage = TransportTraceContext.EnumerateBaggage(headers);
        MSTestAssertions.That(() => baggage.Any(pair => pair.Key == "tenant" && pair.Value == "acme").Should().BeTrue());
        MSTestAssertions.That(() => baggage.Any(pair => pair.Key == "note" && pair.Value == "hello world").Should().BeTrue());
    }

    [TestMethod]
    public void Inject_DoesNotOverwriteAnExplicitTraceParent() {
        // Arrange
        using var source = new ActivitySource(SourceName);
        using var listener = Listen(SourceName);
        using var activity = source.StartActivity("producer")!;
        var headers = new Dictionary<string, string>(StringComparer.Ordinal) {
            [TransportHeaders.TraceParent] = "00-11111111111111111111111111111111-2222222222222222-01",
        };

        // Act
        TransportTraceContext.Inject(headers, activity);

        // Assert: an explicit producer/relay context wins over the ambient activity.
        MSTestAssertions.That(() => headers[TransportHeaders.TraceParent].Should().Be("00-11111111111111111111111111111111-2222222222222222-01"));
        MSTestAssertions.That(() => headers.ContainsKey(TransportHeaders.Baggage).Should().BeFalse());
    }

    [TestMethod]
    public void TryGetParent_RejectsMalformedAndOversizedValues() {
        // Arrange
        var malformed = new Dictionary<string, string>(StringComparer.Ordinal) {
            [TransportHeaders.TraceParent] = "not-a-traceparent",
        };
        var controlCharacters = new Dictionary<string, string>(StringComparer.Ordinal) {
            [TransportHeaders.TraceParent] = "00-11111111111111111111111111111111-2222222222222222-01",
            [TransportHeaders.TraceState] = "bad\nstate",
        };
        var oversizedBaggage = new Dictionary<string, string>(StringComparer.Ordinal) {
            [TransportHeaders.Baggage] = "key=" + new string('x', TransportTraceContext.MaxBaggageLength),
        };

        // Act + Assert
        MSTestAssertions.That(() => TransportTraceContext.TryGetParent(malformed, out _).Should().BeFalse());
        MSTestAssertions.That(() => TransportTraceContext.TryGetParent(controlCharacters, out _).Should().BeFalse());
        MSTestAssertions.That(() => TransportTraceContext.EnumerateBaggage(oversizedBaggage).Should().BeEmpty());
        MSTestAssertions.That(() => TransportTraceContext.Decode("{not-json}").Should().BeNull());
    }

    [TestMethod]
    public void EnumerateBaggage_SkipsMalformedMembers_AndDecodesPercentEncoding() {
        // Arrange
        var headers = new Dictionary<string, string>(StringComparer.Ordinal) {
            [TransportHeaders.Baggage] = "good=hello%20world, no-equals, =missing, quoted=\"value\", bad=%ZZ",
        };

        // Act
        var baggage = TransportTraceContext.EnumerateBaggage(headers);

        // Assert
        MSTestAssertions.That(() => baggage.Any(pair => pair.Key == "good" && pair.Value == "hello world").Should().BeTrue());
        MSTestAssertions.That(() => baggage.Any(pair => pair.Key == "quoted" && pair.Value == "value").Should().BeTrue());
        MSTestAssertions.That(() => baggage.Any(pair => pair.Key == "no-equals").Should().BeFalse());
        MSTestAssertions.That(() => baggage.Any(pair => pair.Key.Length is 0).Should().BeFalse());
        MSTestAssertions.That(() => baggage.Any(pair => pair.Key == "bad").Should().BeFalse());
    }

    [TestMethod]
    public void Encode_KeepsOnlyKnownTraceHeaders() {
        // Arrange
        var headers = new Dictionary<string, string>(StringComparer.Ordinal) {
            [TransportHeaders.TraceParent] = "00-11111111111111111111111111111111-2222222222222222-01",
            [TransportHeaders.TraceState] = "vendor=value",
            [TransportHeaders.Baggage] = "note=ok",
            [TransportHeaders.Tenant] = "acme",
        };

        // Act
        var encoded = TransportTraceContext.Encode(headers);
        var decoded = TransportTraceContext.Decode(encoded);

        // Assert
        MSTestAssertions.That(() => decoded.Should().NotBeNull());
        MSTestAssertions.That(() => decoded!.Count.Should().Be(3));
        MSTestAssertions.That(() => decoded!.ContainsKey(TransportHeaders.Tenant).Should().BeFalse());
    }

    private static ActivityListener Listen(string sourceName) {
        var listener = new ActivityListener {
            ShouldListenTo = source => string.Equals(source.Name, sourceName, StringComparison.Ordinal),
            Sample = static (ref _) => ActivitySamplingResult.AllData,
        };
        ActivitySource.AddActivityListener(listener);

        return listener;
    }
}
