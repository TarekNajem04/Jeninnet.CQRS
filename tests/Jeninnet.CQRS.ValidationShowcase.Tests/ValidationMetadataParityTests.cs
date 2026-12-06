//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//
namespace Jeninnet.CQRS.ValidationShowcase.Tests;

/// <summary>
/// Certifies that one validation descriptor drives the showcase constraints, JSON Schema,
/// client rules, and ProblemDetails projections without drift.
/// </summary>
[TestClass]
public sealed class ValidationMetadataParityTests {
    private static readonly string _snapshotPath = Path.Combine(
        AppContext.BaseDirectory,
        "Snapshots",
        "create-order.metadata.snapshot.json");

    [TestMethod]
    public void Showcase_MetadataSnapshotStaysAligned() {
        var provider = new CreateOrderCommandDescriptorProvider();
        var descriptor = provider.Describe();
        var snapshot = CreateSnapshot(provider, descriptor);
        var mismatches = ValidationMetadataParity.FindAll(descriptor, snapshot);
        var expected = File.ReadAllText(_snapshotPath).ReplaceLineEndings("\n").TrimEnd();
        var actual = ValidationMetadataSnapshotFactory.Serialize(snapshot).ReplaceLineEndings("\n").TrimEnd();

        MSTestAssertions.That(() => mismatches.Should().BeEmpty());
        MSTestAssertions.That(() => actual.Should().Be(expected));
    }

    [TestMethod]
    public void DescriptorDrift_FailsSchemaClientRuleProblemDetailsAndSnapshotGates() {
        var provider = new CreateOrderCommandDescriptorProvider();
        var descriptor = provider.Describe();
        var original = CreateSnapshot(provider, descriptor);
        var expected = ValidationMetadataSnapshotFactory.Serialize(original).ReplaceLineEndings("\n").TrimEnd();
        var mutatedDescriptor = MutateQuantityRule(descriptor);
        var mutatedProvider = new FixedDescriptorProvider(mutatedDescriptor);
        var mutated = CreateSnapshot(mutatedProvider, mutatedDescriptor);
        var mutatedSnapshot = ValidationMetadataSnapshotFactory.Serialize(mutated).ReplaceLineEndings("\n").TrimEnd();

        MSTestAssertions.That(() => ValidationMetadataParity
            .FindSchemaDrift(mutatedDescriptor, original.JsonSchema)
            .Should().NotBeEmpty());
        MSTestAssertions.That(() => ValidationMetadataParity
            .FindClientRuleDrift(mutatedDescriptor, original.ClientRules)
            .Should().NotBeEmpty());
        MSTestAssertions.That(() => ValidationMetadataParity
            .FindProblemDetailsDrift(mutatedDescriptor, original.ProblemDetails)
            .Should().NotBeEmpty());
        MSTestAssertions.That(() => ValidationMetadataParity
            .FindSchemaDrift(mutatedDescriptor, mutated.JsonSchema)
            .Should().BeEmpty());
        MSTestAssertions.That(() => ValidationMetadataParity
            .FindClientRuleDrift(mutatedDescriptor, mutated.ClientRules)
            .Should().BeEmpty());
        MSTestAssertions.That(() => mutatedSnapshot.Should().NotBe(expected));
    }

    [TestMethod]
    public void ClientRules_MarkNestedAndCollectionRulesAsServerAuthoritative() {
        var descriptor = new CreateOrderCommandDescriptorProvider().Describe();
        var clientRules = ValidationMetadataSnapshotFactory.ReadClientRules(WriteClientRules(descriptor));
        var validator = clientRules.Validators.Single();
        var rules = validator.Members.SelectMany(static member => member.Rules).ToArray();

        MSTestAssertions.That(() => clientRules.SchemaVersion.Should().Be("1.0"));
        MSTestAssertions.That(() => validator.Members.Should().OnlyContain(
            static member => !member.Name.Contains('.', StringComparison.Ordinal)));
        MSTestAssertions.That(() => rules
            .Where(static rule => rule.Rule is "Nested" or "ForEach")
            .Should().OnlyContain(static rule => rule.ServerOnly));
        MSTestAssertions.That(() => rules
            .Where(static rule => rule.Rule is not ("Nested" or "ForEach"))
            .Should().OnlyContain(static rule => !rule.ServerOnly));
    }

    private static ValidationMetadataSnapshot CreateSnapshot(
        IValidationDescriptorProvider provider,
        IValidationDescriptor descriptor) {
        var errors = InvalidErrors();

        return ValidationMetadataSnapshotFactory.Create(
            provider,
            ValidationSchemaWriter.WriteToString(descriptor),
            WriteClientRules(descriptor),
            errors);
    }

    private static string WriteClientRules(IValidationDescriptor descriptor) =>
        ClientRulesWriter.WriteToString([descriptor]);

    private static IReadOnlyList<ValidationError> InvalidErrors() {
        var previousCulture = CultureInfo.CurrentUICulture;

        try {
            CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("en");

            var validator = new CreateOrderCommandValidator(new InMemoryUserNameStore());
            var missing = validator.Validate(new CreateOrderCommand(
                "",
                "not-an-email",
                0,
                new AddressDto("", ""),
                []));
            var invalidLine = validator.Validate(new CreateOrderCommand(
                "customer",
                "user@example.com",
                1,
                new AddressDto("Main", "Geleen"),
                [new OrderLineDto("", 0)]));

            return [.. missing.Errors, .. invalidLine.Errors];
        }
        finally {
            CultureInfo.CurrentUICulture = previousCulture;
        }
    }

    private static IValidationDescriptor MutateQuantityRule(IValidationDescriptor descriptor) {
        var members = descriptor.Members.Select(static member =>
            string.Equals(member.Name, "Quantity", StringComparison.Ordinal)
                ? new ValidationMemberDescriptor(
                    "Quantity",
                    [
                        new ValidationRuleDescriptor(
                            "GreaterThan",
                            parameters: new Dictionary<string, object?> { ["Threshold"] = 5 },
                            errorCode: "QTY_MIN_INVALID"),
                    ],
                    typeof(int))
                : member);

        return new ValidationDescriptor(descriptor.ValidatorName, members, descriptor.ValidatedType);
    }

    private sealed class FixedDescriptorProvider(IValidationDescriptor descriptor) : IValidationDescriptorProvider {
        public IValidationDescriptor Describe() => descriptor;
    }
}
