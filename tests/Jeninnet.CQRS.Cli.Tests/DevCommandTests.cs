//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//

using Jeninnet.CQRS.Cli;

namespace Jeninnet.CQRS.Cli.Tests;

[TestClass]
public sealed class DevCommandTests {
    [TestMethod]
    public void Dev_Dry_Run_Prints_Inspector_Url() {
        var output = new StringWriter();
        var error = new StringWriter();

        var exit = CliRunner.Run([
            "dev", "--project", ProjectPath(), "--dry-run",
        ], output, error);

        MSTestAssertions.That(() => exit.Should().Be(0));
        MSTestAssertions.That(() => output.ToString().Should().Contain("inspector: http://127.0.0.1:5088"));
    }

    private static string ProjectPath() =>
        Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..",
            "samples", "Jeninnet.CQRS.Sample.DevHost", "Jeninnet.CQRS.Sample.DevHost.csproj"));

    [TestMethod]
    public void Dev_Refuses_Non_Loopback_Bind_Without_Flag() {
        var output = new StringWriter();
        var error = new StringWriter();

        var exit = CliRunner.Run([
            "dev", "--project", ProjectPath(),
            "--url", "http://0.0.0.0:5088", "--dry-run",
        ], output, error);

        MSTestAssertions.That(() => exit.Should().Be(1));
        MSTestAssertions.That(() => error.ToString().Should().Contain("loopback"));
    }
}
