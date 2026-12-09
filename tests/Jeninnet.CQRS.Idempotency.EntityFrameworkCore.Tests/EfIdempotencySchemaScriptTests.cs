//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//
namespace Jeninnet.CQRS.Idempotency.EntityFrameworkCore.Tests;

/// <summary>
/// Guards the hand-maintained SQL Server baseline against drift from the EF Core model. The gate
/// compares identifiers only; provider-specific type spellings are allowed to differ.
/// </summary>
[TestClass]
public sealed class EfIdempotencySchemaScriptTests {
    [TestMethod]
    public void BaselineScript_MatchesEfModelShape() {
        // Arrange: the SQL Server provider generates the production create script without opening a
        // connection, so the gate stays offline while checking types, lengths, and nullability.
        var options = new DbContextOptionsBuilder<IdempotencyDbContext>()
            .UseSqlServer("Server=localhost;Database=jeninnet_schema_gate;Trusted_Connection=False")
            .Options;
        using var db = new IdempotencyDbContext(options);

        // Act
        var model = SchemaScriptComparer.Parse(db.Database.GenerateCreateScript());
        var baseline = SchemaScriptComparer.Parse(ReadBaseline());

        // Assert: a parser regression must not make the gate pass vacuously.
        MSTestAssertions.That(() => model.Should().NotBeEmpty("The EF create script produced no tables."));
        MSTestAssertions.That(() => baseline.Should().NotBeEmpty("The baseline script produced no tables."));

        var differences = SchemaScriptComparer.Compare(model, baseline);
        MSTestAssertions.That(() => differences.Should().BeEmpty(string.Join(Environment.NewLine, differences)));
    }

    [TestMethod]
    public void BaselineScript_StampsCurrentSchemaVersion() {
        var baseline = ReadBaseline();

        MSTestAssertions.That(() => baseline.Should().Contain(DurabilitySchema.TableName));
        MSTestAssertions.That(() => baseline.Should().Contain(DurabilitySchema.Component));
        MSTestAssertions.That(() => baseline.Should().Contain($"VALUES (N'{DurabilitySchema.Component}', {DurabilitySchema.CurrentVersion}"));
    }

    private static string ReadBaseline() {
        var assembly = typeof(IdempotencyDbContext).Assembly;
        var name = $"{typeof(IdempotencyDbContext).Namespace}.Schema.0001.baseline.sql";
        var stream = assembly.GetManifestResourceStream(name)
            ?? throw new AssertFailedException($"Missing embedded schema script '{name}'.");
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }
}
