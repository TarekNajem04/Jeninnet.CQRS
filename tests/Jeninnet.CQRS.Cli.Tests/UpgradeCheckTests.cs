//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//

using System.Text.Json;
using Jeninnet.CQRS.Cli;
using Jeninnet.CQRS.Versioning;

namespace Jeninnet.CQRS.Cli.Tests;

[TestClass]
public sealed class UpgradeCheckTests {
    [TestMethod]
    public void UpgradeCheck_Reports_Missing_Link() {
        var output = new StringWriter();
        var error = new StringWriter();

        var exit = CliRunner.Run(["upgrade-check", "--assembly", typeof(UpgradeCheckTests).Assembly.Location, "--json"], output, error);

        MSTestAssertions.That(() => exit.Should().Be(1));
        using var document = JsonDocument.Parse(output.ToString());
        MSTestAssertions.That(() => document.RootElement.GetProperty("schemaVersion").GetInt32().Should().Be(1));
        var gaps = document.RootElement.GetProperty("report").GetProperty("paths")[0].GetProperty("gaps");
        MSTestAssertions.That(() => gaps.GetArrayLength().Should().Be(1));
    }

    public sealed class TestUpcasterV1ToV2 : MessageUpcaster<JsonElement> {
        public override int FromVersion => 1;
        public override int ToVersion => 2;
        public override JsonElement Upcast(JsonElement payload) => payload;
    }

    public sealed class TestUpcasterV3ToV4 : MessageUpcaster<JsonElement> {
        public override int FromVersion => 3;
        public override int ToVersion => 4;
        public override JsonElement Upcast(JsonElement payload) => payload;
    }
}
