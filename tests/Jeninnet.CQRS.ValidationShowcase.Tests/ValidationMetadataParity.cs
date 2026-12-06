//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//
namespace Jeninnet.CQRS.ValidationShowcase.Tests;

internal static class ValidationMetadataParity {
    public static IReadOnlyList<string> FindAll(
        IValidationDescriptor descriptor,
        ValidationMetadataSnapshot snapshot) =>
        [
            .. FindSchemaDrift(descriptor, snapshot.JsonSchema),
            .. FindClientRuleDrift(descriptor, snapshot.ClientRules),
            .. FindProblemDetailsDrift(descriptor, snapshot.ProblemDetails),
        ];

    public static IReadOnlyList<string> FindSchemaDrift(
        IValidationDescriptor descriptor,
        SchemaSnapshot schema) {
        var rules = ValidationMetadataSnapshotFactory.Flatten(descriptor);
        var mismatches = new List<string>();

        foreach(var rule in rules) {
            if(!schema.Properties.TryGetValue(rule.Path, out var property)) {
                mismatches.Add($"The descriptor rule '{rule.Kind}' at '{rule.Path}' has no JSON Schema constraint.");
                continue;
            }

            switch(rule.Kind) {
                case "Nested":
                    Require(mismatches, property.Type == "object",
                        $"'{rule.Path}' must be an object in JSON Schema.");
                    break;

                case "ForEach":
                    Require(mismatches, property.Type == "array",
                        $"'{rule.Path}' must be an array in JSON Schema.");
                    break;

                case "NotEmpty":
                    Require(mismatches, property.Required,
                        $"'{rule.Path}' must be required in JSON Schema.");

                    if(property.Type == "array") {
                        Require(mismatches, property.MinItems == 1,
                            $"'{rule.Path}' must have minItems 1 in JSON Schema.");
                    } else {
                        Require(mismatches, property.MinLength == 1,
                            $"'{rule.Path}' must have minLength 1 in JSON Schema.");
                    }

                    break;

                case "Email":
                    Require(mismatches, string.Equals(property.Format, "email", StringComparison.Ordinal),
                        $"'{rule.Path}' must use the email format in JSON Schema.");
                    break;

                case "GreaterThan":
                    if(!TryReadThreshold(rule, out var threshold)) {
                        mismatches.Add($"The descriptor rule at '{rule.Path}' has no numeric Threshold parameter.");
                        break;
                    }

                    Require(mismatches, property.ExclusiveMinimum == threshold,
                        $"'{rule.Path}' must use exclusiveMinimum {threshold.ToString(CultureInfo.InvariantCulture)} in JSON Schema.");
                    break;

                default:
                    mismatches.Add($"The JSON Schema projection does not cover rule kind '{rule.Kind}' at '{rule.Path}'.");
                    break;
            }
        }

        foreach(var path in schema.Properties.Keys) {
            if(!rules.Any(rule => string.Equals(rule.Path, path, StringComparison.Ordinal))) {
                mismatches.Add($"The JSON Schema constraint at '{path}' has no descriptor rule.");
            }
        }

        return mismatches;
    }

    public static IReadOnlyList<string> FindClientRuleDrift(
        IValidationDescriptor descriptor,
        ClientRulesSnapshot clientRules) {
        var rules = ValidationMetadataSnapshotFactory.Flatten(descriptor)
            .Where(static rule => IsTopLevel(rule.Path))
            .ToArray();
        var mismatches = new List<string>();
        var validator = clientRules.Validators.SingleOrDefault(
            candidate => string.Equals(candidate.Name, descriptor.ValidatorName, StringComparison.Ordinal));

        if(validator is null) {
            mismatches.Add($"Client rules do not contain validator '{descriptor.ValidatorName}'.");
            return mismatches;
        }

        if(!string.Equals(validator.Type, descriptor.ValidatedType?.FullName, StringComparison.Ordinal)) {
            mismatches.Add($"Client rules must target '{descriptor.ValidatedType?.FullName}'.");
        }

        foreach(var rule in rules) {
            var member = validator.Members.SingleOrDefault(
                candidate => string.Equals(candidate.Name, rule.Path, StringComparison.Ordinal));

            if(member is null) {
                mismatches.Add($"Client rules do not contain member '{rule.Path}'.");
                continue;
            }

            var clientRule = member.Rules.SingleOrDefault(
                candidate => string.Equals(candidate.Rule, rule.Kind, StringComparison.Ordinal));

            if(clientRule is null) {
                mismatches.Add($"Client rules do not contain rule '{rule.Kind}' for '{rule.Path}'.");
                continue;
            }

            var serverOnly = rule.Kind is "Nested" or "ForEach";
            Require(mismatches, clientRule.ServerOnly == serverOnly,
                $"Client rule '{rule.Kind}' for '{rule.Path}' must{(serverOnly ? string.Empty : " not")} be server-only.");
            Require(mismatches, string.Equals(clientRule.ErrorCode, rule.ErrorCode, StringComparison.Ordinal),
                $"Client rule '{rule.Kind}' for '{rule.Path}' must carry error code '{rule.ErrorCode}'.");
            Require(mismatches, ParametersEqual(clientRule.Parameters, rule.Parameters),
                $"Client rule '{rule.Kind}' for '{rule.Path}' must carry the descriptor parameters.");
        }

        foreach(var member in validator.Members) {
            if(!IsTopLevel(member.Name)) {
                mismatches.Add($"Client rules must not export nested member '{member.Name}'.");
            }

            foreach(var clientRule in member.Rules) {
                if(!rules.Any(rule =>
                    string.Equals(rule.Path, member.Name, StringComparison.Ordinal) &&
                    string.Equals(rule.Kind, clientRule.Rule, StringComparison.Ordinal))) {
                    mismatches.Add($"Client rule '{clientRule.Rule}' for '{member.Name}' has no descriptor rule.");
                }
            }
        }

        return mismatches;
    }

    public static IReadOnlyList<string> FindProblemDetailsDrift(
        IValidationDescriptor descriptor,
        ProblemDetailsSnapshot problemDetails) {
        var rules = ValidationMetadataSnapshotFactory.Flatten(descriptor)
            .Where(static rule => rule.ErrorCode is not null)
            .ToArray();
        var mismatches = new List<string>();

        foreach(var group in rules.GroupBy(static rule => rule.Path, StringComparer.Ordinal)) {
            if(!problemDetails.Errors.TryGetValue(group.Key, out var entry)) {
                mismatches.Add($"ProblemDetails do not contain the validation path '{group.Key}'.");
                continue;
            }

            Require(mismatches, entry.Messages.Count > 0,
                $"ProblemDetails for '{group.Key}' must contain at least one message.");
            Require(mismatches, entry.Messages.Count == group.Count(),
                $"ProblemDetails for '{group.Key}' must contain {group.Count()} message(s), one per descriptor rule.");
            Require(mismatches, entry.Messages.All(static message => !string.IsNullOrWhiteSpace(message)),
                $"ProblemDetails for '{group.Key}' must not contain empty messages.");

            foreach(var rule in group) {
                Require(mismatches, entry.ErrorCodes.Contains(rule.ErrorCode!, StringComparer.Ordinal),
                    $"ProblemDetails for '{group.Key}' must preserve error code '{rule.ErrorCode}'.");
            }
        }

        foreach(var path in problemDetails.Errors.Keys) {
            if(!rules.Any(rule => string.Equals(rule.Path, path, StringComparison.Ordinal))) {
                mismatches.Add($"ProblemDetails contain the validation path '{path}' with no descriptor rule.");
            }
        }

        return mismatches;
    }

    private static void Require(List<string> mismatches, bool condition, string message) {
        if(!condition) {
            mismatches.Add(message);
        }
    }

    private static bool TryReadThreshold(RuleSnapshot rule, out decimal threshold) {
        threshold = default;

        return rule.Parameters.TryGetValue("Threshold", out var value) &&
            decimal.TryParse(value, NumberStyles.Number, CultureInfo.InvariantCulture, out threshold);
    }

    private static bool ParametersEqual(
        IReadOnlyDictionary<string, string> left,
        IReadOnlyDictionary<string, string> right) =>
        left.Count == right.Count &&
        left.All(pair => right.TryGetValue(pair.Key, out var value) &&
            string.Equals(pair.Value, value, StringComparison.Ordinal));

    private static bool IsTopLevel(string path) =>
        !path.Contains('.', StringComparison.Ordinal) &&
        !path.Contains("[]", StringComparison.Ordinal);
}
