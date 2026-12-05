//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//

using System.Reflection;
using System.Runtime.InteropServices;
using System.Text.Json;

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

        var ok = findings.All(static finding => finding.Severity != "error");
        if(options.Json) {
            WriteJson(output, new {
                command = "doctor",
                ok,
                runtime = RuntimeInformation.FrameworkDescription,
                os = RuntimeInformation.OSDescription,
                assembly = options.AssemblyPath,
                types = inspection?.Types.Count,
                handlers = inspection?.Handlers.Count,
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

            foreach(var finding in findings) {
                output.WriteLine($"[{finding.Severity}] {finding.Code}: {finding.Message}");
            }

            output.WriteLine(ok ? "doctor: ok" : "doctor: failed");
        }

        return ok ? 0 : 1;
    }

    private static int Describe(CliOptions options, TextWriter output) {
        var inspection = Load(options);
        var groups = inspection.Handlers
            .GroupBy(static handler => handler.Kind)
            .OrderBy(static group => group.Key, StringComparer.Ordinal)
            .Select(group => new {
                kind = group.Key,
                count = group.Count(),
                handlers = group.Select(ToSummary).ToList(),
            })
            .ToList();

        if(options.Json) {
            WriteJson(output, new {
                command = "describe",
                assembly = inspection.Assembly.GetName().Name,
                types = inspection.Types.Count,
                handlers = inspection.Handlers.Count,
                groups,
            });
        } else {
            output.WriteLine($"assembly: {inspection.Assembly.GetName().Name}");
            output.WriteLine($"types: {inspection.Types.Count}");
            output.WriteLine($"handlers: {inspection.Handlers.Count}");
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

        var messageTypes = options.All
            ? inspection.Handlers.Select(static handler => handler.MessageType).Distinct().OrderBy(static type => type.Name, StringComparer.Ordinal).ToList()
            : [.. inspection.Handlers
                .Where(handler => AssemblyInspector.NamesMatch(handler.MessageType, options.Arguments[0]))
                .Select(static handler => handler.MessageType)
                .Distinct()];

        var routes = messageTypes.Select(messageType => {
            var handlers = inspection.Handlers.Where(handler => handler.MessageType == messageType).ToList();
            var status = handlers.Count == 0
                ? "unrouted"
                : handlers.Count > 1 && handlers.Any(static handler => handler.Kind is "command" or "query" or "stream-query")
                    ? "local-multiple"
                    : "local";

            return new {
                message = messageType.Name,
                fullName = messageType.FullName,
                status,
                handlers = handlers.Select(ToSummary).ToList(),
                explanation = options.Explain
                    ? "Local route derived from handler contracts. Transport/rider routes are runtime registration and are not visible without starting the host."
                    : null,
            };
        }).ToList();

        if(options.Json) {
            WriteJson(output, new {
                command = "describe-routing",
                all = options.All,
                routes,
            });
        } else {
            foreach(var route in routes) {
                output.WriteLine($"{route.message}: {route.status}");
                foreach(var handler in route.handlers) {
                    output.WriteLine($"  {handler.Handler}");
                }

                if(route.explanation is not null) {
                    output.WriteLine($"  explain: {route.explanation}");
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
            WriteJson(output, new { command = "codegen", mode, lines });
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
        if(options.Json) {
            WriteJson(output, new {
                command = "check-env",
                runtime = RuntimeInformation.FrameworkDescription,
                os = RuntimeInformation.OSDescription,
                currentDirectory = Directory.GetCurrentDirectory(),
                assembly = options.AssemblyPath,
                assemblyExists,
                variables,
            });
        } else {
            output.WriteLine($"runtime: {RuntimeInformation.FrameworkDescription}");
            output.WriteLine($"os: {RuntimeInformation.OSDescription}");
            output.WriteLine($"cwd: {Directory.GetCurrentDirectory()}");
            output.WriteLine($"assembly: {(options.AssemblyPath ?? "(not supplied)")}");
            output.WriteLine($"assembly-exists: {assemblyExists}");
            output.WriteLine(variables.Count == 0
                ? "env: no JENINNET_CQRS_* variables"
                : $"env: {string.Join(", ", variables)} (names only)");
        }

        return assemblyExists ? 0 : 1;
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

        Options:
          --assembly <path>              Application assembly to inspect.
          --json                         Stable JSON output.
          --explain                      Include route explanations.
          --all                          Select all messages for describe-routing.
          --timeout <seconds>            Command timeout metadata (default 30).
          --help                         Show this help.
        """;
}
