//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//

namespace Jeninnet.CQRS.Configuration;

/// <summary>Severity of a configuration finding.</summary>
public enum CqrsConfigurationSeverity {
    /// <summary>Informational finding.</summary>
    Info,

    /// <summary>The host can start, but the configuration is risky.</summary>
    Warning,

    /// <summary>The host is misconfigured.</summary>
    Error,
}

/// <summary>One configuration finding with a stable code and a fix hint.</summary>
public sealed record CqrsConfigurationFinding(
    string Code,
    CqrsConfigurationSeverity Severity,
    string Area,
    string Message,
    string? Fix = null);

/// <summary>Read-only configuration report.</summary>
public interface ICqrsConfigurationReport {
    /// <summary>Gets the findings in deterministic order.</summary>
    IReadOnlyList<CqrsConfigurationFinding> Findings { get; }

    /// <summary>Gets a value indicating whether no error findings exist.</summary>
    bool IsValid { get; }

    /// <summary>Returns a stable, redacted text block.</summary>
    string ToText();
}

/// <summary>Deterministic configuration report.</summary>
public sealed class CqrsConfigurationReport : ICqrsConfigurationReport {
    /// <summary>Initializes a report from the supplied findings.</summary>
    public CqrsConfigurationReport(IEnumerable<CqrsConfigurationFinding> findings) {
        Guard.NotNull(findings);
        Findings = [.. findings.Select(static finding => finding with {
            Message = CqrsConfigurationRedaction.Redact(finding.Message),
            Fix = finding.Fix is null ? null : CqrsConfigurationRedaction.Redact(finding.Fix),
        }).OrderBy(static finding => finding.Code, StringComparer.Ordinal)];
    }

    /// <inheritdoc />
    public IReadOnlyList<CqrsConfigurationFinding> Findings { get; }

    /// <inheritdoc />
    public bool IsValid => Findings.All(static finding => finding.Severity != CqrsConfigurationSeverity.Error);

    /// <inheritdoc />
    public string ToText() {
        if(Findings.Count == 0) {
            return "configuration: ok";
        }

        var lines = Findings.Select(static finding =>
            $"[{finding.Severity}] {finding.Code} ({finding.Area}): {finding.Message}"
            + (finding.Fix is null ? string.Empty : $" Fix: {finding.Fix}")).ToList();
        lines.Add(IsValid ? "configuration: ok" : "configuration: failed");
        return string.Join(Environment.NewLine, lines);
    }
}

/// <summary>Validates configuration before startup.</summary>
public interface ICqrsConfigurationValidator {
    /// <summary>Runs the validation.</summary>
    ICqrsConfigurationReport Validate();
}

/// <summary>Exposes a prebuilt configuration report to external tooling.</summary>
public interface ICqrsConfigurationReportProvider {
    /// <summary>Returns the configuration report.</summary>
    ICqrsConfigurationReport GetReport();
}

/// <summary>Options for startup configuration validation.</summary>
public sealed class CqrsConfigurationValidationOptions {
    /// <summary>Gets or sets whether validation runs as a hosted service. Default is true.</summary>
    public bool RunOnStartup { get; set; } = true;

    /// <summary>Gets or sets whether error findings fail startup. Default is false (warn only).</summary>
    public bool FailOnStartup { get; set; }
}

/// <summary>Thrown when startup validation is configured to fail fast.</summary>
public sealed class CqrsConfigurationException(ICqrsConfigurationReport report)
    : InvalidOperationException($"CQRS configuration validation failed.{Environment.NewLine}{report.ToText()}") {
    /// <summary>Gets the failing report.</summary>
    public ICqrsConfigurationReport Report { get; } = report ?? throw new ArgumentNullException(nameof(report));
}

/// <summary>Redacts secrets and connection-string fragments from diagnostic text.</summary>
public static partial class CqrsConfigurationRedaction {
#if NET7_0_OR_GREATER
    [GeneratedRegex(@"(?i)(password|pwd|secret|token|api[-_]?key|connection\s*string)\s*=\s*[^;,\s]+", RegexOptions.Compiled)]
    private static partial Regex SecretPattern();

    private static readonly Regex _secretPattern = SecretPattern();
#else
    private static readonly Regex _secretPattern = new(
        @"(?i)(password|pwd|secret|token|api[-_]?key|connection\s*string)\s*=\s*[^;,\s]+",
        RegexOptions.Compiled,
        TimeSpan.FromSeconds(1));
#endif

    /// <summary>Replaces sensitive assignment values with <c>***</c>.</summary>
    public static string Redact(string value) {
        Guard.NotNull(value);

        return _secretPattern.Replace(value, "$1=***");
    }
}
