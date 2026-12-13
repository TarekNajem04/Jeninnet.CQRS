//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//

namespace Jeninnet.CQRS.Cli;

/// <summary>Starts a loopback-only local development host.</summary>
public static class DevCommands {
    [System.Diagnostics.CodeAnalysis.SuppressMessage(
        "Minor Code Smell",
        "S1075:URIs should not be hardcoded",
        Justification = "The loopback development URL is a CLI default and can be overridden with --url.")]
    private const string DefaultUrl = "http://127.0.0.1:5088";

    /// <summary>Runs the dev command.</summary>
    public static int Run(CliOptions options, TextWriter output, TextWriter error) {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(output);
        ArgumentNullException.ThrowIfNull(error);

        var project = Value(options, "project")
            ?? throw new CliUsageException("dev requires --project <path-to-dev-host.csproj>.");
        var projectPath = Path.GetFullPath(project);
        if(!File.Exists(projectPath)) {
            error.WriteLine($"Project not found: {projectPath}");
            return 1;
        }

        var url = Value(options, "url") ?? DefaultUrl;
        if(!Uri.TryCreate(url, UriKind.Absolute, out var uri)) {
            throw new CliUsageException("--url requires an absolute URL.");
        }

        var allowRemote = options.Values.ContainsKey("allow-remote");
        if(!IsLoopback(uri.Host) && !allowRemote) {
            error.WriteLine("The dev host binds to loopback only. Pass --allow-remote to override.");
            return 1;
        }

        var dryRun = options.Values.ContainsKey("dry-run");
        output.WriteLine($"inspector: {url}");
        output.WriteLine($"project: {projectPath}");
        if(dryRun) {
            output.WriteLine("dry-run: the dev host was not started.");
            return 0;
        }

        // The SDK sets DOTNET_HOST_PATH when it launches the CLI; the PATH fallback keeps a
        // developer invocation working from a plain shell.
        var dotnetHost = Environment.GetEnvironmentVariable("DOTNET_HOST_PATH");
        if(string.IsNullOrWhiteSpace(dotnetHost)) {
            dotnetHost = "dotnet";
        }

        var startInfo = new ProcessStartInfo(dotnetHost) {
            UseShellExecute = false,
        };
        startInfo.ArgumentList.Add("run");
        startInfo.ArgumentList.Add("--project");
        startInfo.ArgumentList.Add(projectPath);
        startInfo.ArgumentList.Add("-c");
        startInfo.ArgumentList.Add("Release");
        startInfo.ArgumentList.Add("--");
        startInfo.ArgumentList.Add("--urls");
        startInfo.ArgumentList.Add(url);

        using var process = Process.Start(startInfo);
        if(process is null) {
            error.WriteLine("Unable to start dotnet run.");
            return 1;
        }

        process.WaitForExit();
        return process.ExitCode;
    }

    private static bool IsLoopback(string host) =>
        string.Equals(host, "localhost", StringComparison.OrdinalIgnoreCase)
        || (IPAddress.TryParse(host, out var address) && IPAddress.IsLoopback(address));

    private static string? Value(CliOptions options, string name) =>
        options.Values.TryGetValue(name, out var value) ? value : null;
}
