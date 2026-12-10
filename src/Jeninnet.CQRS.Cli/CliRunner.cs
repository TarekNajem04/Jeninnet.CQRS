//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//

namespace Jeninnet.CQRS.Cli;

/// <summary>Runs the CLI commands.</summary>
public static class CliRunner {
    private static readonly JsonSerializerOptions _json = new() {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };
    private const string FindingWarning = "warning";
    private const string FindingError = "error";
    private const string HandlerCommand = "command";
    private const string HandlerQuery = "query";
    private const string HandlerStreamQuery = "stream-query";

    /// <summary>Executes one command and returns the process exit code.</summary>
    public static int Run(string[] args, TextWriter output, TextWriter error) {
        ArgumentNullException.ThrowIfNull(args);
        ArgumentNullException.ThrowIfNull(output);
        ArgumentNullException.ThrowIfNull(error);

        try {
            return RunCore(CommandLine.Parse(args), output, error);
        }
        catch(CliUsageException exception) {
            error.WriteLine($"error: {exception.Message}");
            error.WriteLine(Usage);
            return 2;
        }
        catch(Exception exception) {
            error.WriteLine($"error: {exception.Message}");
            return 1;
        }
    }

    private static int RunCore(CliOptions options, TextWriter output, TextWriter error) {
        return options.Command.ToLowerInvariant() switch {
            "help" => Help(output),
            "doctor" => Doctor(options, output),
            "describe" => Describe(options, output),
            "describe-handlers" => DescribeHandlers(options, output),
            "describe-routing" => DescribeRouting(options, output),
            "codegen" => CodegenPreview(options, output),
            "check-env" => CheckEnv(options, output),
            "upgrade-check" => UpgradeCheck(options, output),
            "schema" => SchemaCommands.Run(options, output, error),
            "new" or "scaffold" => ScaffoldingCommands.Run(options, output, error),
            "dev" => DevCommands.Run(options, output, error),
            "outbox" or "dead-letter" or "deadletter" or "deferred" or "saga" => AdminCommands.Run(options, output, error),
            _ => throw new CliUsageException($"Unknown command '{options.Command}'."),
        };
    }

    private static int Help(TextWriter output) {
        output.WriteLine(Usage);
        return 0;
    }

    private static int Doctor(CliOptions options, TextWriter output) {
        var findings = new List<Finding>();
        var inspection = LoadForDoctor(options, findings);
        if(inspection is not null) {
            CheckHandlers(inspection, findings);
        }

        var diagnostics = LoadDiagnostics(inspection, findings);
        var ok = findings.All(static finding => finding.Severity != FindingError);
        WriteDoctorResult(options, output, inspection, diagnostics, findings, ok);

        return ok ? 0 : 1;
    }

    private static AssemblyInspection? LoadForDoctor(CliOptions options, List<Finding> findings) {
        if(string.IsNullOrWhiteSpace(options.AssemblyPath)) {
            findings.Add(new Finding(FindingWarning, "CLI001", "No --assembly supplied; the handler graph was not inspected."));

            return null;
        }

        try {
            return AssemblyInspector.Inspect(options.AssemblyPath);
        }
        catch(Exception exception) {
            findings.Add(new Finding(FindingError, "CLI002", $"Assembly load failed: {exception.Message}"));

            return null;
        }
    }

    private static void CheckHandlers(AssemblyInspection inspection, List<Finding> findings) {
        if(inspection.Handlers.Count == 0) {
            findings.Add(new Finding(FindingWarning, "CLI003", "No CQRS handlers were discovered in the assembly."));
        }

        foreach(var group in inspection.Handlers
            .Where(static handler => handler.Kind is HandlerCommand or HandlerQuery or HandlerStreamQuery)
            .GroupBy(static handler => (handler.Kind, Message: handler.MessageType.FullName))
            .Where(static group => group.Count() > 1)) {
            findings.Add(new Finding(FindingError, "CLI004", $"Message '{group.Key.Message}' has {group.Count()} {group.Key.Kind} handlers; only one will run."));
        }

        foreach(var handler in inspection.Handlers.Where(static handler => handler.IsOpenGeneric)) {
            findings.Add(new Finding(FindingWarning, "CLI005", $"Handler '{handler.HandlerType.Name}' is an open generic; registration must close it."));
        }
    }

    private static CqrsApplicationDescription? LoadDiagnostics(AssemblyInspection? inspection, List<Finding> findings) {
        if(inspection is null) {
            return null;
        }

        var diagnostics = ApplicationDiagnostics.TryLoad(inspection, out var diagnosticsError);
        if(diagnosticsError is not null) {
            findings.Add(new Finding(FindingWarning, "CLI006", diagnosticsError));
        }

        if(diagnostics is null) {
            return null;
        }

        foreach(var warning in diagnostics.Warnings) {
            findings.Add(new Finding(FindingWarning, "CLI007", warning));
        }

        foreach(var component in diagnostics.Components) {
            if(component.Status.Contains(FindingError, StringComparison.OrdinalIgnoreCase)
                || component.Status.Contains("missing", StringComparison.OrdinalIgnoreCase)) {
                findings.Add(new Finding(FindingError, "CLI008", $"{component.Kind} '{component.Name}' is {component.Status}."));
            } else if(component.Status.Contains(FindingWarning, StringComparison.OrdinalIgnoreCase)
                  || component.Status.Contains("degraded", StringComparison.OrdinalIgnoreCase)) {
                findings.Add(new Finding(FindingWarning, "CLI009", $"{component.Kind} '{component.Name}' is {component.Status}."));
            }
        }

        return diagnostics;
    }

    private static void WriteDoctorResult(
        CliOptions options,
        TextWriter output,
        AssemblyInspection? inspection,
        CqrsApplicationDescription? diagnostics,
        List<Finding> findings,
        bool ok) {
        if(options.Json) {
            WriteJson(output, new {
                command = "doctor",
                schemaVersion = 1,
                ok,
                runtime = RuntimeInformation.FrameworkDescription,
                os = RuntimeInformation.OSDescription,
                assembly = options.AssemblyPath,
                types = inspection?.Types.Count,
                handlers = inspection?.Handlers.Count,
                diagnostics = diagnostics is null ? null : new {
                    application = diagnostics.ApplicationName,
                    components = diagnostics.Components,
                    warnings = diagnostics.Warnings,
                },
                findings,
            });

            return;
        }

        output.WriteLine($"runtime: {RuntimeInformation.FrameworkDescription}");
        output.WriteLine($"os: {RuntimeInformation.OSDescription}");
        if(inspection is not null) {
            output.WriteLine($"assembly: {inspection.Assembly.GetName().Name}");
            output.WriteLine($"types: {inspection.Types.Count}");
            output.WriteLine($"handlers: {inspection.Handlers.Count}");
        }

        if(diagnostics is not null) {
            output.WriteLine($"application: {diagnostics.ApplicationName}");
            foreach(var component in diagnostics.Components) {
                output.WriteLine($"  {component.Kind}: {component.Name} [{component.Status}]{(component.Detail is null ? string.Empty : $" - {component.Detail}")}");
            }
        }

        foreach(var finding in findings) {
            output.WriteLine($"[{finding.Severity}] {finding.Code}: {finding.Message}");
        }

        output.WriteLine(ok ? "doctor: ok" : "doctor: failed");
    }

    private static int Describe(CliOptions options, TextWriter output) {
        var inspection = Load(options);
        var diagnostics = ApplicationDiagnostics.TryLoad(inspection, out var diagnosticsError);
        var handlers = diagnostics is null
            ? inspection.Handlers.Select(ToSummary).ToList()
            : diagnostics.Handlers.Select(ToSummary).ToList();
        var components = diagnostics?.Components ?? [];
        var groups = handlers
            .GroupBy(static handler => handler.Kind)
            .OrderBy(static group => group.Key, StringComparer.Ordinal)
            .Select(group => new HandlerGroup(group.Key, group.Count(), group.ToList()))
            .ToList();

        WriteDescribeResult(options, output, new DescribeReport(inspection, diagnostics, diagnosticsError, handlers, components, groups));

        return 0;
    }

    private static void WriteDescribeResult(CliOptions options, TextWriter output, DescribeReport report) {
        if(options.Json) {
            WriteJson(output, new {
                command = "describe",
                schemaVersion = 1,
                assembly = report.Inspection.Assembly.GetName().Name,
                types = report.Inspection.Types.Count,
                handlers = report.Handlers.Count,
                diagnosticsAvailable = report.Diagnostics is not null,
                diagnosticsError = report.DiagnosticsError,
                application = report.Diagnostics?.ApplicationName,
                components = report.Components,
                warnings = report.Diagnostics?.Warnings ?? [],
                groups = report.Groups,
            });

            return;
        }

        output.WriteLine($"assembly: {report.Inspection.Assembly.GetName().Name}");
        output.WriteLine($"types: {report.Inspection.Types.Count}");
        output.WriteLine($"handlers: {report.Handlers.Count}");

        if(report.Diagnostics is not null) {
            output.WriteLine($"application: {report.Diagnostics.ApplicationName}");
            foreach(var component in report.Components) {
                output.WriteLine($"  {component.Kind}: {component.Name} [{component.Status}]");
            }
        }

        foreach(var group in report.Groups) {
            output.WriteLine($"{group.Kind} ({group.Count})");
            foreach(var handler in group.Handlers) {
                output.WriteLine($"  {handler.Handler} -> {handler.Message}{(handler.Result is null ? string.Empty : $" => {handler.Result}")}");
            }
        }
    }

    private static int DescribeHandlers(CliOptions options, TextWriter output) {
        var inspection = Load(options);
        if(options.Arguments.Count == 0) {
            throw new CliUsageException("describe-handlers requires a type name.");
        }

        var name = options.Arguments[0];
        var handlers = AssemblyInspector.HandlersFor(inspection, name);
        var candidates = inspection.Types
            .Where(type => AssemblyInspector.NamesMatch(type, name))
            .Select(type => new {
                type = type.Name,
                fullName = type.FullName,
                discovered = handlers.Any(handler => handler.HandlerType == type),
                reason = handlers.Any(handler => handler.HandlerType == type)
                    ? "implements a CQRS handler contract"
                    : "does not implement a CQRS handler contract",
            })
            .ToList();

        if(options.Json) {
            WriteJson(output, new {
                command = "describe-handlers",
                schemaVersion = 1,
                name,
                discovered = handlers.Select(ToSummary).ToList(),
                candidates,
            });
        } else {
            if(handlers.Count > 0) {
                foreach(var handler in handlers) {
                    output.WriteLine($"discovered: {handler.HandlerType.Name} as {handler.Kind} for {handler.MessageType.Name}");
                }
            } else {
                output.WriteLine($"no handler discovered for '{name}'");
            }

            foreach(var candidate in candidates) {
                output.WriteLine($"candidate: {candidate.type} ({candidate.reason})");
            }
        }

        return handlers.Count > 0 || candidates.Count > 0 ? 0 : 1;
    }

    private static int DescribeRouting(CliOptions options, TextWriter output) {
        var inspection = Load(options);
        if(!options.All && options.Arguments.Count == 0) {
            throw new CliUsageException("describe-routing requires a type name or --all.");
        }

        var diagnostics = ApplicationDiagnostics.TryLoad(inspection, out _);
        var routing = ApplicationDiagnostics.TryLoadRouting(inspection, out _);
        var name = options.Arguments.Count > 0 ? options.Arguments[0] : null;
        var explain = options.Explain
            ? "Local route derived from handler contracts. Transport/rider routes are runtime registration and are not visible without starting the host."
            : null;
        var routes = BuildRoutingRoutes(inspection, diagnostics, routing, options, name, explain);

        if(routes.Count == 0) {
            routes = BuildFallbackRoutes(inspection, options, name, explain);
        }

        if(!options.All && routes.Count == 0 && name is not null) {
            routes.Add(new RouteSummary(name, "unrouted", [], explain));
        }

        WriteRoutingResult(options, output, diagnostics, routing, routes);

        return 0;
    }

    private static List<RouteSummary> BuildRoutingRoutes(
        AssemblyInspection inspection,
        CqrsApplicationDescription? diagnostics,
        ICqrsRoutingDiagnostics? routing,
        CliOptions options,
        string? name,
        string? explain) {
        var routes = new List<RouteSummary>();

        if(routing is not null) {
            AddRoutingRoutes(routes, inspection, routing, options, name, explain);
        }

        if(diagnostics is not null) {
            AddDiagnosticRoutes(routes, diagnostics, options, name, explain);
        }

        return routes;
    }

    private static void AddRoutingRoutes(
        List<RouteSummary> routes,
        AssemblyInspection inspection,
        ICqrsRoutingDiagnostics routing,
        CliOptions options,
        string? name,
        string? explain) {
        var messageType = name is null
            ? null
            : inspection.Handlers.Select(static handler => handler.MessageType).FirstOrDefault(type => NamesMatch(type.Name, name));
        var explanations = options.All
            ? routing.DescribeTopology().Routes
            : messageType is null
                ? []
                : [routing.ExplainRouting(messageType)];

        routes.AddRange(explanations.Select(route => new RouteSummary(
            route.MessageType,
            route.Status,
            route.Destinations,
            options.Explain ? route.Reason ?? explain : null)));
    }

    private static void AddDiagnosticRoutes(
        List<RouteSummary> routes,
        CqrsApplicationDescription diagnostics,
        CliOptions options,
        string? name,
        string? explain) {
        foreach(var route in diagnostics.Routes.Where(route =>
            (options.All || (name is not null && (NamesMatch(route.Message, name) || route.Handlers.Any(handler => NamesMatch(handler, name))))) &&
            !routes.Any(existing => NamesMatch(existing.Message, route.Message) && string.Equals(existing.Status, route.Status, StringComparison.OrdinalIgnoreCase)))) {
            routes.Add(new RouteSummary(
                route.Message,
                route.Status,
                route.Handlers,
                options.Explain ? route.Explanation ?? explain : null));
        }
    }

    private static List<RouteSummary> BuildFallbackRoutes(AssemblyInspection inspection, CliOptions options, string? name, string? explain) {
        var routes = new List<RouteSummary>();
        var messageTypes = options.All
            ? inspection.Handlers.Select(static handler => handler.MessageType).Distinct().OrderBy(static type => type.Name, StringComparer.Ordinal).ToList()
            : [.. inspection.Handlers
                .Where(handler => name is not null && AssemblyInspector.NamesMatch(handler.MessageType, name))
                .Select(static handler => handler.MessageType)
                .Distinct()];

        foreach(var messageType in messageTypes) {
            var handlers = inspection.Handlers.Where(handler => handler.MessageType == messageType).ToList();
            var status = handlers.Count == 0
                ? "unrouted"
                : handlers.Count > 1 && handlers.Any(static handler => handler.Kind is HandlerCommand or HandlerQuery or HandlerStreamQuery)
                    ? "local-multiple"
                    : "local";

            routes.Add(new RouteSummary(messageType.Name, status, [.. handlers.Select(static handler => handler.HandlerType.Name)], explain));
        }

        return routes;
    }

    private static void WriteRoutingResult(
        CliOptions options,
        TextWriter output,
        CqrsApplicationDescription? diagnostics,
        ICqrsRoutingDiagnostics? routing,
        IReadOnlyList<RouteSummary> routes) {
        if(options.Json) {
            WriteJson(output, new {
                command = "describe-routing",
                schemaVersion = 1,
                all = options.All,
                diagnosticsAvailable = diagnostics is not null,
                routingDiagnosticsAvailable = routing is not null,
                routes,
            });

            return;
        }

        foreach(var route in routes) {
            output.WriteLine($"{route.Message}: {route.Status}");
            foreach(var handler in route.Handlers) {
                output.WriteLine($"  {handler}");
            }

            if(route.Explanation is not null) {
                output.WriteLine($"  explain: {route.Explanation}");
            }
        }

        if(routes.Count == 0) {
            output.WriteLine("unrouted: no local handler found");
        }
    }

    private static int CodegenPreview(CliOptions options, TextWriter output) {
        var inspection = Load(options);
        var mode = ResolveCodegenMode(options);
        var lines = mode switch {
            "handler" or "handlers" => inspection.Handlers.Select(RegistrationLine).ToList(),
            "endpoint" or "endpoints" => inspection.Handlers.Select(EndpointLine).ToList(),
            _ => throw new CliUsageException("codegen preview supports 'handler' or 'endpoint'."),
        };

        WriteCodegenResult(options, output, mode, lines);

        return 0;
    }

    private static string ResolveCodegenMode(CliOptions options) {
        var argument = options.Arguments.Count > 0 ? options.Arguments[0] : null;

        return argument?.Equals("preview", StringComparison.OrdinalIgnoreCase) == true
            ? options.Arguments.Count > 1 ? options.Arguments[1].ToLowerInvariant() : "handler"
            : argument?.ToLowerInvariant() ?? "handler";
    }

    private static void WriteCodegenResult(CliOptions options, TextWriter output, string mode, List<string> lines) {
        if(options.Json) {
            WriteJson(output, new {
                command = "codegen",
                schemaVersion = 1,
                mode,
                lines
            });

            return;
        }

        foreach(var line in lines) {
            output.WriteLine(line);
        }
    }

    private static int CheckEnv(CliOptions options, TextWriter output) {
        var variables = Environment.GetEnvironmentVariables()
            .Keys
            .Cast<string>()
            .Where(static name => name.StartsWith("JENINNET_CQRS_", StringComparison.OrdinalIgnoreCase))
            .OrderBy(static name => name, StringComparer.Ordinal)
            .ToList();

        var assemblyExists = string.IsNullOrWhiteSpace(options.AssemblyPath) || File.Exists(Path.GetFullPath(options.AssemblyPath));
        var environment = LoadEnvironment(options, assemblyExists);
        var componentFailures = environment.Diagnostics?.Components
            .Where(static component => component.Status.Contains(FindingError, StringComparison.OrdinalIgnoreCase)
                || component.Status.Contains("missing", StringComparison.OrdinalIgnoreCase))
            .ToList() ?? [];
        var ok = assemblyExists
            && environment.DiagnosticsError is null
            && environment.ConfigurationError is null
            && componentFailures.Count == 0
            && (environment.Configuration?.IsValid ?? true);

        WriteCheckEnvResult(options, output, variables, assemblyExists, environment, ok);

        return ok ? 0 : 1;
    }

    private static (CqrsApplicationDescription? Diagnostics, ICqrsConfigurationReport? Configuration, string? DiagnosticsError, string? ConfigurationError)
        LoadEnvironment(CliOptions options, bool assemblyExists) {
        if(!assemblyExists || string.IsNullOrWhiteSpace(options.AssemblyPath)) {
            return (null, null, null, null);
        }

        try {
            var load = Task.Run(() => {
                var inspection = AssemblyInspector.Inspect(options.AssemblyPath);
                var description = ApplicationDiagnostics.TryLoad(inspection, out var error);
                var report = ApplicationConfiguration.TryLoad(inspection, out var reportError);

                return (Description: description, Error: error, Report: report, ReportError: reportError);
            });

            if(!load.Wait(options.Timeout)) {
                return (null, null, $"Timed out after {options.Timeout} while loading diagnostics.", null);
            }

            return (load.Result.Description, load.Result.Report, load.Result.Error, load.Result.ReportError);
        }
        catch(Exception exception) {
            return (null, null, exception.Message, null);
        }
    }

    private static void WriteCheckEnvResult(
        CliOptions options,
        TextWriter output,
        List<string> variables,
        bool assemblyExists,
        (CqrsApplicationDescription? Diagnostics, ICqrsConfigurationReport? Configuration, string? DiagnosticsError, string? ConfigurationError) environment,
        bool ok) {
        if(options.Json) {
            WriteJson(output, new {
                command = "check-env",
                schemaVersion = 1,
                ok,
                runtime = RuntimeInformation.FrameworkDescription,
                os = RuntimeInformation.OSDescription,
                currentDirectory = Directory.GetCurrentDirectory(),
                assembly = options.AssemblyPath,
                assemblyExists,
                diagnosticsError = environment.DiagnosticsError,
                diagnostics = environment.Diagnostics is null ? null : new {
                    application = environment.Diagnostics.ApplicationName,
                    components = environment.Diagnostics.Components,
                    warnings = environment.Diagnostics.Warnings,
                },
                configuration = environment.Configuration,
                configurationError = environment.ConfigurationError,
                variables,
            });

            return;
        }

        output.WriteLine($"runtime: {RuntimeInformation.FrameworkDescription}");
        output.WriteLine($"os: {RuntimeInformation.OSDescription}");
        output.WriteLine($"cwd: {Directory.GetCurrentDirectory()}");
        output.WriteLine($"assembly: {options.AssemblyPath ?? "(not supplied)"}");
        output.WriteLine($"assembly-exists: {assemblyExists}");
        output.WriteLine(variables.Count == 0
            ? "env: no JENINNET_CQRS_* variables"
            : $"env: {string.Join(", ", variables)} (names only)");

        if(environment.Diagnostics is not null) {
            output.WriteLine($"application: {environment.Diagnostics.ApplicationName}");
            foreach(var component in environment.Diagnostics.Components) {
                output.WriteLine($"  {component.Kind}: {component.Name} [{component.Status}]");
            }
        }

        if(environment.DiagnosticsError is not null) {
            output.WriteLine($"diagnostics-error: {environment.DiagnosticsError}");
        }

        if(environment.Configuration is not null) {
            output.WriteLine(environment.Configuration.ToText());
        }

        if(environment.ConfigurationError is not null) {
            output.WriteLine($"configuration-error: {environment.ConfigurationError}");
        }

        output.WriteLine(ok ? "check-env: ok" : "check-env: failed");
    }

    private static int UpgradeCheck(CliOptions options, TextWriter output) {
        var inspection = Load(options);
        var upcasters = new List<IMessageUpcaster>();
        var warnings = new List<string>();

        foreach(var type in inspection.Types
            .Where(static type => type is { IsClass: true, IsAbstract: false } &&
                                  (type.IsPublic || type.IsNestedPublic) &&
                                  typeof(IMessageUpcaster).IsAssignableFrom(type))) {
            try {
                upcasters.Add((IMessageUpcaster)Activator.CreateInstance(type)!);
            }
            catch(Exception exception) {
                warnings.Add($"{type.Name}: cannot instantiate upcaster ({exception.Message}).");
            }
        }

        var report = MessageUpgradeInspector.Analyze(upcasters);
        if(options.Json) {
            WriteJson(output, new {
                command = "upgrade-check",
                schemaVersion = 1,
                report,
                warnings,
            });
        } else {
            output.WriteLine(report.ToText());
            foreach(var warning in warnings) {
                output.WriteLine($"warning: {warning}");
            }
        }

        return report.IsComplete && warnings.Count == 0 ? 0 : 1;
    }

    private static AssemblyInspection Load(CliOptions options) {
        if(string.IsNullOrWhiteSpace(options.AssemblyPath)) {
            throw new CliUsageException("--assembly <path> is required for this command.");
        }

        return AssemblyInspector.Inspect(options.AssemblyPath);
    }

    private static HandlerSummary ToSummary(HandlerInfo handler) => new(
        handler.HandlerType.Name,
        handler.MessageType.Name,
        handler.ResultType?.Name,
        handler.Kind);

    private static HandlerSummary ToSummary(CqrsDiagnosticHandler handler) => new(
        handler.Handler,
        handler.Message,
        handler.Result,
        handler.Kind);

    private static bool NamesMatch(string value, string name) =>
        string.Equals(value, name, StringComparison.OrdinalIgnoreCase)
        || value.EndsWith("." + name, StringComparison.OrdinalIgnoreCase)
        || value.EndsWith("+" + name, StringComparison.OrdinalIgnoreCase);

    private static string RegistrationLine(HandlerInfo handler) {
        var message = handler.MessageType.Name;
        var handlerName = handler.HandlerType.Name;
        return handler.Kind switch {
            HandlerCommand when handler.ResultType is not null => $"services.AddTransient<ICommandHandler<{message}, {handler.ResultType.Name}>, {handlerName}>();",
            HandlerCommand => $"services.AddTransient<ICommandHandler<{message}>, {handlerName}>();",
            HandlerQuery => $"services.AddTransient<IQueryHandler<{message}, {handler.ResultType!.Name}>, {handlerName}>();",
            HandlerStreamQuery => $"services.AddTransient<IStreamQueryHandler<{message}, {handler.ResultType!.Name}>, {handlerName}>();",
            "notification" => $"services.AddTransient<INotificationHandler<{message}>, {handlerName}>();",
            "behavior" => $"services.AddTransient(typeof(IPipelineBehavior<,>), typeof({handlerName}));",
            _ => $"// unsupported handler kind: {handler.Kind}",
        };
    }

    private static string EndpointLine(HandlerInfo handler) {
        var message = handler.MessageType.Name;
        return handler.Kind switch {
            HandlerCommand when handler.ResultType is not null => $"app.MapCqrsCommand<{message}, {handler.ResultType.Name}>(\"/api/{message}\", \"POST\");",
            HandlerCommand => $"app.MapCqrsCommand<{message}>(\"/api/{message}\", \"POST\");",
            HandlerQuery => $"app.MapCqrsQuery<{message}, {handler.ResultType!.Name}>(\"/api/{message}\");",
            HandlerStreamQuery => $"app.MapCqrsStream<{message}, {handler.ResultType!.Name}>(\"/api/{message}\");",
            _ => $"// no endpoint convention for {handler.Kind} {message}",
        };
    }

    private static void WriteJson(TextWriter output, object value) =>
        output.WriteLine(JsonSerializer.Serialize(value, _json));

    private sealed record Finding(string Severity, string Code, string Message);
    private sealed record HandlerSummary(string Handler, string Message, string? Result, string Kind);

    private sealed record HandlerGroup(string Kind, int Count, IReadOnlyList<HandlerSummary> Handlers);

    private sealed record DescribeReport(
        AssemblyInspection Inspection,
        CqrsApplicationDescription? Diagnostics,
        string? DiagnosticsError,
        IReadOnlyList<HandlerSummary> Handlers,
        IReadOnlyList<CqrsDiagnosticComponent> Components,
        IReadOnlyList<HandlerGroup> Groups);
    private sealed record RouteSummary(string Message, string Status, IReadOnlyList<string> Handlers, string? Explanation);

    private const string Usage = """
        jeninnet-cqrs <command> [options]

        Commands:
          doctor                         Check the runtime and optional application assembly.
          describe                       List discovered handlers.
          describe-handlers <type>       Explain why a handler type was or was not discovered.
          describe-routing <type>        Show the local route for a message type.
          describe-routing --all         Show local routes for every discovered message.
          codegen preview <handler|endpoint>  Preview registration or endpoint code.
          check-env                      Check runtime, working directory, and CQRS environment variable names.
          upgrade-check                  Report known message versions and missing upcaster links.
          schema export|check            Export a schema manifest/JSON Schema/OpenAPI/AsyncAPI or check a baseline.
          new command|query|endpoint|saga|transport-test  Scaffold a feature.
          dev --project <path>            Start the loopback dev host and print the inspector URL.
          outbox list|show|replay|purge   Operate the durable outbox.
          dead-letter list|show|replay|purge  Operate dead letters.
          deferred list|show|cancel|reschedule  Operate deferred messages.
          saga list|show|mark-terminal   Operate durable sagas.

        Admin options:
          --tenant <id>                  Filter by tenant.
          --type <name>                  Filter by message/state type.
          --status <status>              Filter by status.
          --limit <n>                    Maximum rows (default 100).
          --key <key>                    Row key for show/replay/cancel.
          --actor <name>                 Audit actor (default current user).
          --due <timestamp>              New due instant for deferred reschedule.
          --state-type <name>            Saga state type for show/mark-terminal.
          --id <saga-id>                 Saga id for show/mark-terminal.
          --older-than <timestamp>       Upper bound for the row timestamp.
          --newer-than <timestamp>       Lower bound for the row timestamp.
          --dry-run                      Count only (default for purge).
          --confirm                      Execute a destructive purge.
          --batch-size <n>               Maximum rows per purge batch.

        Options:
          --assembly <path>              Application assembly to inspect.
          --name <name>                  Scaffold name.
          --namespace <namespace>        Scaffold namespace.
          --output <path>                Scaffold output directory.
          --baseline <path>              Committed schema manifest or AsyncAPI document for schema check.
          --format <name>                schema format: manifest, json-schema, openapi, or asyncapi.
          --title <text>                 AsyncAPI info title.
          --api-version <version>        AsyncAPI info version.
          --prefix <text>                AsyncAPI transport naming prefix (default cqrs).
          --force                        Allow overwriting scaffold files.
          --project <path>               Dev host project.
          --url <url>                    Dev host URL (loopback by default).
          --allow-remote                 Allow a non-loopback dev host bind.
          --json                         Stable JSON output.
          --explain                      Include route explanations.
          --all                          Select all messages for describe-routing.
          --timeout <seconds>            Command timeout metadata (default 30).
          --help                         Show this help.
        """;
}
