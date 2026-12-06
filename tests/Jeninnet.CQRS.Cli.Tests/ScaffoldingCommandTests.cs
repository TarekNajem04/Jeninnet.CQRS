//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//

namespace Jeninnet.CQRS.Cli.Tests;

[TestClass]
public sealed class ScaffoldingCommandTests {
    [TestMethod]
    public void New_Command_Dry_Run_Plans_Without_Writing() {
        var directory = NewDirectory();
        try {
            var output = new StringWriter();
            var error = new StringWriter();

            var exit = CliRunner.Run([
                "new", "command", "--name", "CreateOrder", "--namespace", "Demo.Features",
                "--output", directory, "--dry-run", "--json",
            ], output, error);

            MSTestAssertions.That(() => exit.Should().Be(0));
            using var document = JsonDocument.Parse(output.ToString());
            MSTestAssertions.That(() => document.RootElement.GetProperty("dryRun").GetBoolean().Should().BeTrue());
            MSTestAssertions.That(() => document.RootElement.GetProperty("files").GetArrayLength().Should().Be(3));
            MSTestAssertions.That(() => File.Exists(Path.Combine(directory, "CreateOrderCommand.cs")).Should().BeFalse());
        }
        finally {
            TryDelete(directory);
        }
    }

    [TestMethod]
    public void New_Command_Writes_And_Requires_Force_To_Overwrite() {
        var directory = NewDirectory();
        try {
            var writeOutput = new StringWriter();
            var writeError = new StringWriter();
            var writeExit = CliRunner.Run([
                "new", "command", "--name", "CreateOrder", "--namespace", "Demo.Features", "--output", directory,
            ], writeOutput, writeError);

            MSTestAssertions.That(() => writeExit.Should().Be(0));
            MSTestAssertions.That(() => File.Exists(Path.Combine(directory, "CreateOrderCommand.cs")).Should().BeTrue());

            var againOutput = new StringWriter();
            var againError = new StringWriter();
            var againExit = CliRunner.Run([
                "new", "command", "--name", "CreateOrder", "--namespace", "Demo.Features", "--output", directory,
            ], againOutput, againError);

            MSTestAssertions.That(() => againExit.Should().Be(1));
            MSTestAssertions.That(() => againError.ToString().Should().Contain("--force"));

            var forceOutput = new StringWriter();
            var forceError = new StringWriter();
            var forceExit = CliRunner.Run([
                "new", "command", "--name", "CreateOrder", "--namespace", "Demo.Features", "--output", directory, "--force",
            ], forceOutput, forceError);

            MSTestAssertions.That(() => forceExit.Should().Be(0));
        }
        finally {
            TryDelete(directory);
        }
    }

    [TestMethod]
    public void New_Endpoint_UsesTheSourceGeneratedMetadataPath() {
        var directory = NewDirectory();
        try {
            var output = new StringWriter();
            var error = new StringWriter();
            var exit = CliRunner.Run([
                "new", "endpoint", "--name", "CreateOrder", "--namespace", "Demo.Features", "--output", directory,
            ], output, error);

            var content = File.ReadAllText(Path.Combine(directory, "CreateOrderEndpoint.cs"));

            MSTestAssertions.That(() => exit.Should().Be(0));
            MSTestAssertions.That(() => content.Should().Contain("[CqrsEndpoint("));
            MSTestAssertions.That(() => content.Should().Contain("typeof(CreateOrderRequest)"));
            MSTestAssertions.That(() => content.Should().Contain("public static partial class CreateOrderEndpoint"));
            MSTestAssertions.That(() => content.Should().NotContain("MapCqrsCommand"));
        }
        finally {
            TryDelete(directory);
        }
    }

    private static string NewDirectory() {
        var directory = Path.Combine(Path.GetTempPath(), $"cqrs-scaffold-{Guid.NewGuid():N}");
        Directory.CreateDirectory(directory);
        return directory;
    }

    private static void TryDelete(string directory) {
        try {
            Directory.Delete(directory, recursive: true);
        }
        catch(IOException) {
            // Temporary test directory; ignore cleanup races.
        }
    }
}
