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
        AssemblyInspection? inspection = null;

        if(string.IsNullOrWhiteSpace(options.AssemblyPath)) {
            findings.Add(new Finding("warning", "CLI001", "No --assembly supplied; the handler graph was not inspected."));
        } else {
            try {
                inspection = AssemblyInspector.Inspect(options.AssemblyPath);
            }
            catch(Exception exception) {
                findings.Add(new Finding("error", "CLI002", $"Assembly load failed: {exception.Message}"));
            }
        }

        if(inspection is not null) {
            if(inspection.Handlers.Count == 0) {
                findings.Add(new Finding("warning", "CLI003", "No CQRS handlers were discovered in the assembly."));
            }

            foreach(var group in inspection.Handlers
                .Where(static handler => handler.Kind is "command" or "query" or "stream-query")
                .GroupBy(static handler => (handler.Kind, Message: handler.MessageType.FullName))) {
                if(group.Count() > 1) {
                    findings.Add(new Finding("error", "CLI004", $"Message '{group.Key.Message}' has {group.Count()} {group.Key.Kind} handlers; only one will run."));
                }
            }

            foreach(var handler in inspection.Handlers.Where(static handler => handler.IsOpenGeneric)) {
                findings.Add(new Finding("warning", "CLI005", $"Handler '{handler.HandlerType.Name}' is an open generic; registration must close it."));
            }
        }

        CqrsApplicationDescription? diagnostics = null;
        if(inspection is not null) {
            diagnostics = ApplicationDiagnostics.TryLoad(inspection, out var diagnosticsError);
            if(diagnosticsError is not null) {
                findings.Add(new Finding("warning", "CLI006", diagnosticsError));
            }

            if(diagnostics is not null) {
                foreach(var warning in diagnostics.Warnings) {
                    findings.Add(new Finding("warning", "CLI007", warning));
                }

                foreach(var component in diagnostics.Components) {
                    if(component.Status.Contains("error", StringComparison.OrdinalIgnoreCase)
                        || component.Status.Contains("missing", StringComparison.OrdinalIgnoreCase)) {
                        findings.Add(new Finding("error", "CLI008", $"{component.Kind} '{component.Name}' is {component.Status}."));
                    } else if(component.Status.Contains("warning", StringComparison.OrdinalIgnoreCase)
                          || component.Status.Contains("degraded", StringComparison.OrdinalIgnoreCase)) {
                        findings.Add(new Finding("warning", "CLI009", $"{component.Kind} '{component.Name}' is {component.Status}."));
                    }
                }
            }
        }

        var ok = findings.All(static finding => finding.Severity != "error");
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
        } else {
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

        return ok ? 0 : 1;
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
            .Select(group => new {
                kind = group.Key,
                count = group.Count(),
                handlers = group.ToList(),
            })
            .ToList();

        if(options.Json) {
            WriteJson(output, new {
                command = "describe",
                schemaVersion = 1,
                assembly = inspection.Assembly.GetName().Name,
                types = inspection.Types.Count,
                handlers = handlers.Count,
                diagnosticsAvailable = diagnostics is not null,
                diagnosticsError,
                application = diagnostics?.ApplicationName,
                components,
                warnings = diagnostics?.Warnings ?? [],
                groups,
            });
        } else {
            output.WriteLine($"assembly: {inspection.Assembly.GetName().Name}");
            output.WriteLine($"types: {inspection.Types.Count}");
            output.WriteLine($"handlers: {handlers.Count}");
            if(diagnostics is not null) {
                output.WriteLine($"application: {diagnostics.ApplicationName}");
                foreach(var component in components) {
                    output.WriteLine($"  {component.Kind}: {component.Name} [{component.Status}]");
                }
            }

            foreach(var group in groups) {
                output.WriteLine($"{group.kind} ({group.count})");
                foreach(var handler in group.handlers) {
                    output.WriteLine($"  {handler.Handler} -> {handler.Message}{(handler.Result is null ? string.Empty : $" => {handler.Result}")}");
                }
            }
        }

        return 0;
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
        var routes = new List<RouteSummary>();
        var name = options.Arguments.Count > 0 ? options.Arguments[0] : null;
        var explain = options.Explain
            ? "Local route derived from handler contracts. Transport/rider routes are runtime registration and are not visible without starting the host."
            : null;

        if(routing is not null) {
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

        if(diagnostics is not null) {
            foreach(var route in diagnostics.Routes
                .Where(route => options.All
                    || (name is not null && (NamesMatch(route.Message, name) || route.Handlers.Any(handler => NamesMatch(handler, name)))))) {
                if(!routes.Any(existing => NamesMatch(existing.Message, route.Message) && string.Equals(existing.Status, route.Status, StringComparison.OrdinalIgnoreCase))) {
                    routes.Add(new RouteSummary(
                        route.Message,
                        route.Status,
                        route.Handlers,
                        options.Explain ? route.Explanation ?? explain : null));
                }
            }
        }

        if(routes.Count == 0) {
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
                    : handlers.Count > 1 && handlers.Any(static handler => handler.Kind is "command" or "query" or "stream-query")
                        ? "local-multiple"
                        : "local";

                routes.Add(new RouteSummary(messageType.Name, status, [.. handlers.Select(static handler => handler.HandlerType.Name)], explain));
            }
        }

        if(!options.All && routes.Count == 0 && name is not null) {
            routes.Add(new RouteSummary(name, "unrouted", [], explain));
        }

        if(options.Json) {
            WriteJson(output, new {
                command = "describe-routing",
                schemaVersion = 1,
                all = options.All,
                diagnosticsAvailable = diagnostics is not null,
                routingDiagnosticsAvailable = routing is not null,
                routes,
            });
        } else {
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

        return 0;
    }

    private static int CodegenPreview(CliOptions options, TextWriter output) {
        var inspection = Load(options);
        var modeArgument = options.Arguments.Count > 0 && options.Arguments[0].Equals("preview", StringComparison.OrdinalIgnoreCase)
            ? options.Arguments.Count > 1 ? options.Arguments[1] : "handler"
            : options.Arguments.Count > 0 ? options.Arguments[0] : "handler";
        var mode = modeArgument.ToLowerInvariant();
        var lines = new List<string>();

        if(mode is "handler" or "handlers") {
            foreach(var handler in inspection.Handlers) {
                lines.Add(RegistrationLine(handler));
            }
        } else if(mode is "endpoint" or "endpoints") {
            foreach(var handler in inspection.Handlers) {
                lines.Add(EndpointLine(handler));
            }
        } else {
            throw new CliUsageException("codegen preview supports 'handler' or 'endpoint'.");
        }

        if(options.Json) {
            WriteJson(output, new {
                command = "codegen",
                schemaVersion = 1,
                mode,
                lines
            });
        } else {
            foreach(var line in lines) {
                output.WriteLine(line);
            }
        }

        return 0;
    }

    private static int CheckEnv(CliOptions options, TextWriter output) {
        var variables = Environment.GetEnvironmentVariables()
            .Keys
            .Cast<string>()
            .Where(static name => name.StartsWith("JENINNET_CQRS_", StringComparison.OrdinalIgnoreCase))
            .OrderBy(static name => name, StringComparer.Ordinal)
            .ToList();

        var assemblyExists = string.IsNullOrWhiteSpace(options.AssemblyPath) || File.Exists(Path.GetFullPath(options.AssemblyPath));
        CqrsApplicationDescription? diagnostics = null;
        ICqrsConfigurationReport? configuration = null;
        string? diagnosticsError = null;
        string? configurationError = null;

        if(assemblyExists && !string.IsNullOrWhiteSpace(options.AssemblyPath)) {
            try {
                var load = Task.Run(() => {
                    var inspection = AssemblyInspector.Inspect(options.AssemblyPath);
                    var description = ApplicationDiagnostics.TryLoad(inspection, out var error);
                    var report = ApplicationConfiguration.TryLoad(inspection, out var reportError);
                    return (Description: description, Error: error, Report: report, ReportError: reportError);
                });

                if(!load.Wait(options.Timeout)) {
                    diagnosticsError = $"Timed out after {options.Timeout} while loading diagnostics.";
                } else {
                    diagnostics = load.Result.Description;
                    diagnosticsError = load.Result.Error;
                    configuration = load.Result.Report;
                    configurationError = load.Result.ReportError;
                }
            }
            catch(Exception exception) {
                diagnosticsError = exception.Message;
            }
        }

        var componentFailures = diagnostics?.Components
            .Where(static component => component.Status.Contains("error", StringComparison.OrdinalIgnoreCase)
                || component.Status.Contains("missing", StringComparison.OrdinalIgnoreCase))
            .ToList() ?? [];
        var ok = assemblyExists
            && diagnosticsError is null
            && configurationError is null
            && componentFailures.Count == 0
            && (configuration?.IsValid ?? true);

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
                diagnosticsError,
                diagnostics = diagnostics is null ? null : new {
                    application = diagnostics.ApplicationName,
                    components = diagnostics.Components,
                    warnings = diagnostics.Warnings,
                },
                configuration,
                configurationError,
                variables,
            });
        } else {
            output.WriteLine($"runtime: {RuntimeInformation.FrameworkDescription}");
            output.WriteLine($"os: {RuntimeInformation.OSDescription}");
            output.WriteLine($"cwd: {Directory.GetCurrentDirectory()}");
            output.WriteLine($"assembly: {options.AssemblyPath ?? "(not supplied)"}");
            output.WriteLine($"assembly-exists: {assemblyExists}");
            output.WriteLine(variables.Count == 0
                ? "env: no JENINNET_CQRS_* variables"
                : $"env: {string.Join(", ", variables)} (names only)");

            if(diagnostics is not null) {
                output.WriteLine($"application: {diagnostics.ApplicationName}");
                foreach(var component in diagnostics.Components) {
                    output.WriteLine($"  {component.Kind}: {component.Name} [{component.Status}]");
                }
            }

            if(diagnosticsError is not null) {
                output.WriteLine($"diagnostics-error: {diagnosticsError}");
            }

            if(configuration is not null) {
                output.WriteLine(configuration.ToText());
            }

            if(configurationError is not null) {
                output.WriteLine($"configuration-error: {configurationError}");
            }

            output.WriteLine(ok ? "check-env: ok" : "check-env: failed");
        }

        return ok ? 0 : 1;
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
            "command" when handler.ResultType is not null => $"services.AddTransient<ICommandHandler<{message}, {handler.ResultType.Name}>, {handlerName}>();",
            "command" => $"services.AddTransient<ICommandHandler<{message}>, {handlerName}>();",
            "query" => $"services.AddTransient<IQueryHandler<{message}, {handler.ResultType!.Name}>, {handlerName}>();",
            "stream-query" => $"services.AddTransient<IStreamQueryHandler<{message}, {handler.ResultType!.Name}>, {handlerName}>();",
            "notification" => $"services.AddTransient<INotificationHandler<{message}>, {handlerName}>();",
            "behavior" => $"services.AddTransient(typeof(IPipelineBehavior<,>), typeof({handlerName}));",
            _ => $"// unsupported handler kind: {handler.Kind}",
        };
    }

    private static string EndpointLine(HandlerInfo handler) {
        var message = handler.MessageType.Name;
        return handler.Kind switch {
            "command" when handler.ResultType is not null => $"app.MapCqrsCommand<{message}, {handler.ResultType.Name}>(\"/api/{message}\", \"POST\");",
            "command" => $"app.MapCqrsCommand<{message}>(\"/api/{message}\", \"POST\");",
            "query" => $"app.MapCqrsQuery<{message}, {handler.ResultType!.Name}>(\"/api/{message}\");",
            "stream-query" => $"app.MapCqrsStream<{message}, {handler.ResultType!.Name}>(\"/api/{message}\");",
            _ => $"// no endpoint convention for {handler.Kind} {message}",
        };
    }

    private static void WriteJson(TextWriter output, object value) =>
        output.WriteLine(JsonSerializer.Serialize(value, _json));

    private sealed record Finding(string Severity, string Code, string Message);
    private sealed record HandlerSummary(string Handler, string Message, string? Result, string Kind);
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
