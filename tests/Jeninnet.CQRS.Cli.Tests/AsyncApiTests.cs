//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//
using Jeninnet.CQRS.Transports;

namespace Jeninnet.CQRS.Cli.Tests;

/// <summary>
/// AsyncAPI export characterization: deterministic ordering, command/event roles, transport
/// topology, headers, CLI export, and the drift gate.
/// </summary>
[TestClass]
public sealed class AsyncApiTests {
    public TestContext? TestContext { get; set; }

    [TestMethod]
    public void Write_IsDeterministic_AndContainsChannelsOperationsAndHeaders() {
        // Arrange
        var manifest = CreateManifest();
        var options = CreateOptions();

        // Act
        var first = MessageSchemaAsyncApi.Write(manifest, options);
        var second = MessageSchemaAsyncApi.Write(manifest, options);

        // Assert
        MSTestAssertions.That(() => first.Should().Be(second));
        MSTestAssertions.That(() => first.Should().Contain("\"asyncapi\": \"3.1.0\""));

        using var document = JsonDocument.Parse(first);
        var root = document.RootElement;
        MSTestAssertions.That(() => root.GetProperty("info").GetProperty("title").GetString().Should().Be("Orders"));
        MSTestAssertions.That(() => root.GetProperty("info").GetProperty("version").GetString().Should().Be("2.0.0"));
        MSTestAssertions.That(() => root.GetProperty("defaultContentType").GetString().Should().Be("application/json"));

        var channels = root.GetProperty("channels");
        MSTestAssertions.That(() => channels.GetProperty("SchemaCreateOrderChannel").GetProperty("address").GetString().Should().Be("orders.create-order.queue"));
        MSTestAssertions.That(() => channels.GetProperty("SchemaOrderCreatedChannel").GetProperty("address").GetString().Should().Be("orders.order-created"));

        var operations = root.GetProperty("operations");
        MSTestAssertions.That(() => operations.GetProperty("receiveSchemaCreateOrder").GetProperty("action").GetString().Should().Be("receive"));
        MSTestAssertions.That(() => operations.GetProperty("sendSchemaOrderCreated").GetProperty("action").GetString().Should().Be("send"));
        MSTestAssertions.That(() => operations.GetProperty("sendSchemaOrderCreated").GetProperty("messages")[0].GetProperty("$ref").GetString()
            .Should().Be("#/channels/SchemaOrderCreatedChannel/messages/SchemaOrderCreated"));

        var messages = root.GetProperty("components").GetProperty("messages");
        MSTestAssertions.That(() => messages.GetProperty("SchemaCreateOrder").GetProperty("payload").GetProperty("$ref").GetString().Should().Be("#/components/schemas/SchemaCreateOrder"));
        MSTestAssertions.That(() => messages.GetProperty("SchemaOrderCreated").GetProperty("x-cqrs-message-version").GetInt32().Should().Be(1));
        MSTestAssertions.That(() => messages.GetProperty("SchemaOrderCreated").GetProperty("x-cqrs-owner").GetString().Should().Be("orders-team"));

        var headers = root.GetProperty("components").GetProperty("schemas").GetProperty("CqrsTransportHeaders");
        MSTestAssertions.That(() => headers.GetProperty("properties").TryGetProperty("traceparent", out _).Should().BeTrue());
        MSTestAssertions.That(() => headers.GetProperty("properties").TryGetProperty("x-correlation-id", out _).Should().BeTrue());
    }

    [TestMethod]
    public void Write_ChangesWhenTopologyChanges_AndRejectsEmptyAddresses() {
        // Arrange
        var manifest = CreateManifest();
        var first = MessageSchemaAsyncApi.Write(manifest, CreateOptions());
        var changed = CreateOptions();
        changed.Routes = new Dictionary<string, AsyncApiMessageRoute>(StringComparer.Ordinal) {
            [typeof(SchemaCreateOrder).FullName!] = new("orders.changed-queue", AsyncApiMessageRole.Receive),
            [typeof(SchemaOrderCreated).FullName!] = new("orders.changed-topic", AsyncApiMessageRole.Send),
        };

        // Act
        var second = MessageSchemaAsyncApi.Write(manifest, changed);

        // Assert
        MSTestAssertions.That(() => first.Should().NotBe(second));
        MSTestAssertions.That(() => second.Should().Contain("orders.changed-topic"));

        var invalid = CreateOptions();
        invalid.Routes = new Dictionary<string, AsyncApiMessageRoute>(StringComparer.Ordinal) {
            [typeof(SchemaCreateOrder).FullName!] = new("", AsyncApiMessageRole.Receive),
        };

        MSTestAssertions.That(() => FluentActions.Invoking(() => MessageSchemaAsyncApi.Write(manifest, invalid))
            .Should().ThrowExactly<ArgumentException>());
    }

    [TestMethod]
    public void Write_ChangesWhenTheMessageSchemaVersionChanges() {
        // Arrange
        var manifest = CreateManifest();
        var changed = manifest with {
            Messages = [.. manifest.Messages.Select(static message => message with { Version = message.Version + 1 })],
        };

        // Act
        var first = MessageSchemaAsyncApi.Write(manifest, CreateOptions());
        var second = MessageSchemaAsyncApi.Write(changed, CreateOptions());

        // Assert
        MSTestAssertions.That(() => first.Should().NotBe(second));
        MSTestAssertions.That(() => second.Should().Contain("\"x-cqrs-message-version\": 2"));
    }

    [TestMethod]
    public void CliExport_WritesTheCommittedAsyncApiSnapshot() {
        // Arrange
        var assembly = typeof(SchemaOrderCreated).Assembly.Location;
        var outputPath = TempFile(".asyncapi.json");
        var expectedPath = Path.Combine(AppContext.BaseDirectory, "Snapshots", "orders.asyncapi.json");

        try {
            // Act
            var (exit, _, error) = Run(
                "schema",
                "export",
                "--assembly", assembly,
                "--type", nameof(SchemaOrderCreated),
                "--format", "asyncapi",
                "--title", "Orders",
                "--api-version", "2.0.0",
                "--prefix", "orders",
                "--output", outputPath);

            // Assert
            MSTestAssertions.That(() => exit.Should().Be(0));
            MSTestAssertions.That(() => error.Should().BeEmpty());
            MSTestAssertions.That(() => File.Exists(expectedPath).Should().BeTrue());
            MSTestAssertions.That(() => File.ReadAllText(outputPath).Should().Be(File.ReadAllText(expectedPath)));
        }
        finally {
            Delete(outputPath);
        }
    }

    [TestMethod]
    public void CliCheck_AsyncApi_ReportsDrift() {
        // Arrange
        var assembly = typeof(SchemaOrderCreated).Assembly.Location;
        var baselinePath = TempFile(".asyncapi.json");

        try {
            var (exportExit, _, _) = Run(
                "schema",
                "export",
                "--assembly", assembly,
                "--type", nameof(SchemaOrderCreated),
                "--format", "asyncapi",
                "--title", "Orders",
                "--api-version", "2.0.0",
                "--prefix", "orders",
                "--output", baselinePath);

            // Act: the committed document matches the current assembly.
            var (unchangedExit, unchangedOutput, _) = Run(
                "schema",
                "check",
                "--assembly", assembly,
                "--type", nameof(SchemaOrderCreated),
                "--format", "asyncapi",
                "--title", "Orders",
                "--api-version", "2.0.0",
                "--prefix", "orders",
                "--baseline", baselinePath,
                "--json");

            File.WriteAllText(baselinePath, File.ReadAllText(baselinePath).Replace("orders.", "legacy.", StringComparison.Ordinal));
            var (driftedExit, driftedOutput, _) = Run(
                "schema",
                "check",
                "--assembly", assembly,
                "--type", nameof(SchemaOrderCreated),
                "--format", "asyncapi",
                "--title", "Orders",
                "--api-version", "2.0.0",
                "--prefix", "orders",
                "--baseline", baselinePath,
                "--json");

            // Assert
            MSTestAssertions.That(() => exportExit.Should().Be(0));
            MSTestAssertions.That(() => unchangedExit.Should().Be(0));
            MSTestAssertions.That(() => driftedExit.Should().Be(1));

            using var unchangedReport = JsonDocument.Parse(unchangedOutput);
            using var driftedReport = JsonDocument.Parse(driftedOutput);
            MSTestAssertions.That(() => unchangedReport.RootElement.GetProperty("compatible").GetBoolean().Should().BeTrue());
            MSTestAssertions.That(() => driftedReport.RootElement.GetProperty("compatible").GetBoolean().Should().BeFalse());
        }
        finally {
            Delete(baselinePath);
        }
    }

    private static MessageSchemaManifest CreateManifest() =>
        MessageSchemaGenerator.Generate(
            typeof(SchemaOrderCreated).Assembly,
            [typeof(SchemaCreateOrder), typeof(SchemaOrderCreated)]);

    private static AsyncApiExportOptions CreateOptions() =>
        new() {
            Title = "Orders",
            Version = "2.0.0",
            Routes = new Dictionary<string, AsyncApiMessageRoute>(StringComparer.Ordinal) {
                [typeof(SchemaCreateOrder).FullName!] = new("orders.create-order.queue", AsyncApiMessageRole.Receive),
                [typeof(SchemaOrderCreated).FullName!] = new("orders.order-created", AsyncApiMessageRole.Send),
            },
        };

    private static (int Exit, string Output, string Error) Run(params string[] args) {
        var output = new StringWriter();
        var error = new StringWriter();
        var exit = CliRunner.Run(args, output, error);

        return (exit, output.ToString(), error.ToString());
    }

    private static string TempFile(string extension) =>
        Path.Combine(Path.GetTempPath(), $"cqrs123-{Guid.NewGuid():N}{extension}");

    private static void Delete(string path) {
        try {
            File.Delete(path);
        }
        catch(IOException) {
            // The test process may still hold the file; the temp file is harmless.
        }
    }
}
