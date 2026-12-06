//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//
using System.Text.Json;
using System.Text.Json.Nodes;
using Jeninnet.CQRS.Cli;
using Jeninnet.CQRS.Diagnostics.Schema;
using Jeninnet.CQRS.Schema;

namespace Jeninnet.CQRS.Cli.Tests;

/// <summary>
/// Schema registry characterization: deterministic manifests, JSON Schema/OpenAPI export, the
/// compatibility gate, and the CLI exit codes.
/// </summary>
[TestClass]
public sealed class SchemaTests {
    public TestContext? TestContext { get; set; }

    [TestMethod]
    public void Generator_IsDeterministicAndCapturesMessageShape() {
        // Arrange
        var types = new[] { typeof(SchemaOrderPlaced) };

        // Act
        var first = MessageSchemaGenerator.Generate(typeof(SchemaOrderPlaced).Assembly, types);
        var firstJson = MessageSchemaJson.Write(first);
        var secondJson = MessageSchemaJson.Write(MessageSchemaGenerator.Generate(typeof(SchemaOrderPlaced).Assembly, types));
        var roundTrip = MessageSchemaJson.Read(firstJson);

        // Assert
        MSTestAssertions.That(() => firstJson.Should().Be(secondJson));
        MSTestAssertions.That(() => first.Messages.Should().HaveCount(1));
        var message = first.Messages[0];
        MSTestAssertions.That(() => message.Version.Should().Be(2));
        MSTestAssertions.That(() => message.Owner.Should().Be("orders-team"));
        MSTestAssertions.That(() => message.Properties.Should().HaveCount(5));

        var amount = message.Properties.Single(static property => property.Name == "amount");
        MSTestAssertions.That(() => amount.JsonType.Should().Be("number"));
        MSTestAssertions.That(() => amount.Format.Should().Be("decimal"));
        MSTestAssertions.That(() => amount.Required.Should().BeTrue());
        MSTestAssertions.That(() => amount.Nullable.Should().BeFalse());

        var note = message.Properties.Single(static property => property.Name == "note");
        MSTestAssertions.That(() => note.Required.Should().BeFalse());
        MSTestAssertions.That(() => note.Nullable.Should().BeTrue());

        var orderId = message.Properties.Single(static property => property.Name == "orderId");
        MSTestAssertions.That(() => orderId.Format.Should().Be("uuid"));

        var tags = message.Properties.Single(static property => property.Name == "tags");
        MSTestAssertions.That(() => tags.JsonType.Should().Be("array"));
        MSTestAssertions.That(() => tags.ItemJsonType.Should().Be("string"));

        var priority = message.Properties.Single(static property => property.Name == "priority");
        MSTestAssertions.That(() => priority.JsonType.Should().Be("integer"));
        MSTestAssertions.That(() => priority.EnumValues.Should().Equal(["0", "1"]));

        MSTestAssertions.That(() => roundTrip.Messages.Should().HaveCount(1));
        MSTestAssertions.That(() => roundTrip.Messages[0].FullName.Should().Be(message.FullName));
    }

    [TestMethod]
    public void Compatibility_AllowsOptionalAddition_AndRejectsRequiredAddition() {
        // Arrange
        var baseline = Manifest(
            new MessageSchemaProperty("id", "string", Required: true, Nullable: false));
        var optional = Manifest(
            new MessageSchemaProperty("id", "string", Required: true, Nullable: false),
            new MessageSchemaProperty("note", "string", Required: false, Nullable: true));
        var required = Manifest(
            new MessageSchemaProperty("id", "string", Required: true, Nullable: false),
            new MessageSchemaProperty("note", "string", Required: true, Nullable: false));

        // Act
        var optionalReport = MessageSchemaCompatibility.Check(baseline, optional);
        var requiredReport = MessageSchemaCompatibility.Check(baseline, required);

        // Assert
        MSTestAssertions.That(() => optionalReport.IsCompatible.Should().BeTrue());
        MSTestAssertions.That(() => optionalReport.Compatible.Should().Contain(change => change.Kind == "property-optional-added"));
        MSTestAssertions.That(() => requiredReport.IsCompatible.Should().BeFalse());
        MSTestAssertions.That(() => requiredReport.Breaking.Should().Contain(change => change.Kind == "property-required-added"));
    }

    [TestMethod]
    public void Compatibility_VersionBumpAllowsBreakingPropertyChange() {
        // Arrange
        var baseline = Manifest(
            version: 1,
            new MessageSchemaProperty("id", "string", Required: true, Nullable: false),
            new MessageSchemaProperty("note", "string", Required: false, Nullable: true));
        var current = Manifest(
            version: 2,
            new MessageSchemaProperty("id", "string", Required: true, Nullable: false));

        // Act
        var report = MessageSchemaCompatibility.Check(baseline, current);

        // Assert
        MSTestAssertions.That(() => report.IsCompatible.Should().BeTrue());
        MSTestAssertions.That(() => report.Warnings.Should().Contain(warning => warning.Contains("version 1 -> 2")));
    }

    [TestMethod]
    public void SchemaExport_WritesManifestJsonSchemaAndOpenApi() {
        // Arrange
        var assembly = typeof(SchemaOrderPlaced).Assembly.Location;
        var manifestPath = TempFile(".json");
        var schemaPath = TempFile(".schema.json");
        var openApiPath = TempFile(".openapi.json");

        try {
            // Act
            var manifestExit = Run("schema", "export", "--assembly", assembly, "--type", nameof(SchemaOrderPlaced), "--output", manifestPath).Exit;
            var schemaExit = Run("schema", "export", "--assembly", assembly, "--type", nameof(SchemaOrderPlaced), "--format", "json-schema", "--output", schemaPath).Exit;
            var openApiExit = Run("schema", "export", "--assembly", assembly, "--type", nameof(SchemaOrderPlaced), "--format", "openapi", "--output", openApiPath).Exit;

            using var manifest = JsonDocument.Parse(File.ReadAllText(manifestPath));
            using var schema = JsonDocument.Parse(File.ReadAllText(schemaPath));
            using var openApi = JsonDocument.Parse(File.ReadAllText(openApiPath));

            // Assert
            MSTestAssertions.That(() => manifestExit.Should().Be(0));
            MSTestAssertions.That(() => schemaExit.Should().Be(0));
            MSTestAssertions.That(() => openApiExit.Should().Be(0));
            MSTestAssertions.That(() => manifest.RootElement.GetProperty("schemaVersion").GetInt32().Should().Be(1));
            MSTestAssertions.That(() => manifest.RootElement.GetProperty("messages")[0].GetProperty("version").GetInt32().Should().Be(2));
            MSTestAssertions.That(() => schema.RootElement.GetProperty("$defs").TryGetProperty(nameof(SchemaOrderPlaced), out _).Should().BeTrue());
            MSTestAssertions.That(() => openApi.RootElement.GetProperty("openapi").GetString().Should().Be("3.1.0"));
            MSTestAssertions.That(() => openApi.RootElement.GetProperty("components").GetProperty("schemas").TryGetProperty(nameof(SchemaOrderPlaced), out _).Should().BeTrue());
        }
        finally {
            Delete(manifestPath);
            Delete(schemaPath);
            Delete(openApiPath);
        }
    }

    [TestMethod]
    public void SchemaCheck_PassesUnchangedBaseline_AndFailsABreakingChange() {
        // Arrange
        var assembly = typeof(SchemaOrderPlaced).Assembly.Location;
        var baselinePath = TempFile(".json");

        try {
            var exportExit = Run("schema", "export", "--assembly", assembly, "--type", nameof(SchemaOrderPlaced), "--output", baselinePath).Exit;
            MSTestAssertions.That(() => exportExit.Should().Be(0));

            // Act: the committed baseline matches the current assembly.
            var unchangedExit = Run("schema", "check", "--assembly", assembly, "--type", nameof(SchemaOrderPlaced), "--baseline", baselinePath).Exit;

            // Mutate the baseline: changing the amount from number to string is breaking.
            var baselineNode = JsonNode.Parse(File.ReadAllText(baselinePath))!.AsObject();
            var amount = baselineNode["messages"]!.AsArray()[0]!["properties"]!.AsArray()
                .Single(property => property!["name"]!.GetValue<string>() == "amount")!;
            amount["jsonType"] = "string";
            File.WriteAllText(baselinePath, baselineNode.ToJsonString(new JsonSerializerOptions { WriteIndented = true }));

            var breaking = Run("schema", "check", "--assembly", assembly, "--type", nameof(SchemaOrderPlaced), "--baseline", baselinePath, "--json");
            using var report = JsonDocument.Parse(breaking.Output);

            // Assert
            MSTestAssertions.That(() => unchangedExit.Should().Be(0));
            MSTestAssertions.That(() => breaking.Exit.Should().Be(1));
            MSTestAssertions.That(() => report.RootElement.GetProperty("compatible").GetBoolean().Should().BeFalse());
            MSTestAssertions.That(() => report.RootElement.GetProperty("breaking").EnumerateArray()
                .Any(change => change.GetProperty("kind").GetString() == "property-type-changed")
                .Should().BeTrue());
        }
        finally {
            Delete(baselinePath);
        }
    }

    private static MessageSchemaManifest Manifest(params MessageSchemaProperty[] properties) =>
        Manifest(1, properties);

    private static MessageSchemaManifest Manifest(int version, params MessageSchemaProperty[] properties) =>
        new(MessageSchemaManifest.CurrentSchemaVersion, [
            new MessageSchema(
                "SchemaTests.Message",
                "Message",
                version,
                "application/json",
                properties),
        ]);

    private static (int Exit, string Output, string Error) Run(params string[] args) {
        var output = new StringWriter();
        var error = new StringWriter();
        var exit = CliRunner.Run(args, output, error);

        return (exit, output.ToString(), error.ToString());
    }

    private static string TempFile(string extension) =>
        Path.Combine(Path.GetTempPath(), $"cqrs86-{Guid.NewGuid():N}{extension}");

    private static void Delete(string path) {
        try {
            File.Delete(path);
        }
        catch(IOException) {
            // The test process may still hold the file; the temp file is harmless.
        }
    }
}
