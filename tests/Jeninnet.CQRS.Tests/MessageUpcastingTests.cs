//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//

using System.Text.Json;
using Jeninnet.CQRS.Versioning;

namespace Jeninnet.CQRS.Tests;

[TestClass]
public sealed class MessageUpcastingTests {
    [TestMethod]
    public void Chain_Applies_Upcasters_In_Order() {
        var first = new FirstUpcaster();
        var second = new SecondUpcaster();
        var policy = new MessageUpgradePolicy([new JsonMessageUpgrader(first), new JsonMessageUpgrader(second)]);
        var payload = JsonSerializer.SerializeToElement(new { id = "1" });

        var upgraded = (JsonElement)policy.Upgrade(payload, typeof(JsonElement), 1);

        MSTestAssertions.That(() => upgraded.GetProperty("status").GetString().Should().Be("new"));
        MSTestAssertions.That(() => upgraded.GetProperty("source").GetString().Should().Be("v3"));
    }

    [TestMethod]
    public void Chain_Is_Deterministic() {
        var policy = new MessageUpgradePolicy([new JsonMessageUpgrader(new FirstUpcaster()), new JsonMessageUpgrader(new SecondUpcaster())]);
        var payload = JsonSerializer.SerializeToElement(new { id = "1" });

        var first = (JsonElement)policy.Upgrade(payload, typeof(JsonElement), 1);
        var second = (JsonElement)policy.Upgrade(payload, typeof(JsonElement), 1);

        MSTestAssertions.That(() => first.GetRawText().Should().Be(second.GetRawText()));
    }

    [TestMethod]
    public void Missing_Link_Fails_With_Type_And_Versions() {
        var policy = new MessageUpgradePolicy([new JsonMessageUpgrader(new FirstUpcaster()), new JsonMessageUpgrader(new ThirdUpcaster())]);
        var payload = JsonSerializer.SerializeToElement(new { id = "1" });

        var thrown = Capture(() => policy.Upgrade(payload, typeof(JsonElement), 1));

        MSTestAssertions.That(() => thrown.Should().BeOfType<UnknownMessageVersionException>());
        MSTestAssertions.That(() => thrown!.Message.Should().Contain("2"));
    }

    [TestMethod]
    public void Inspector_Reports_Missing_Link_And_Current_Version() {
        var report = MessageUpgradeInspector.Analyze([new FirstUpcaster(), new ThirdUpcaster()]);

        MSTestAssertions.That(() => report.Paths.Should().HaveCount(1));
        MSTestAssertions.That(() => report.Paths[0].CurrentVersion.Should().Be(4));
        MSTestAssertions.That(() => report.Paths[0].Gaps.Should().Contain("missing upcaster from version 2 to version 3."));
        MSTestAssertions.That(() => report.IsComplete.Should().BeFalse());
        MSTestAssertions.That(() => report.ToText().Should().Contain("upgrade-check: incomplete"));
    }

    [TestMethod]
    public void Inspector_Is_Complete_For_Contiguous_Chain() {
        var report = MessageUpgradeInspector.Analyze([new FirstUpcaster(), new SecondUpcaster()]);

        MSTestAssertions.That(() => report.IsComplete.Should().BeTrue());
        MSTestAssertions.That(() => report.Paths[0].CurrentVersion.Should().Be(3));
        MSTestAssertions.That(() => report.Paths[0].Steps.Should().HaveCount(2));
    }

    private static Exception? Capture(Action action) {
        try {
            action();
            return null;
        }
        catch(Exception exception) {
            return exception;
        }
    }

    private sealed class FirstUpcaster : MessageUpcaster<JsonElement> {
        public override int FromVersion => 1;
        public override int ToVersion => 2;
        public override JsonElement Upcast(JsonElement payload) =>
            JsonSerializer.SerializeToElement(new { id = payload.GetProperty("id").GetString(), status = "new" });
    }

    private sealed class SecondUpcaster : MessageUpcaster<JsonElement> {
        public override int FromVersion => 2;
        public override int ToVersion => 3;
        public override JsonElement Upcast(JsonElement payload) =>
            JsonSerializer.SerializeToElement(new { id = payload.GetProperty("id").GetString(), status = payload.GetProperty("status").GetString(), source = "v3" });
    }

    private sealed class ThirdUpcaster : MessageUpcaster<JsonElement> {
        public override int FromVersion => 3;
        public override int ToVersion => 4;
        public override JsonElement Upcast(JsonElement payload) => payload;
    }
}
