//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//

using System.Reflection;
using Jeninnet.CQRS.Interfaces;

namespace Jeninnet.CQRS.Cli;

/// <summary>One handler discovered in an application assembly.</summary>
public sealed record HandlerInfo(Type HandlerType, Type MessageType, Type? ResultType, string Kind, bool IsOpenGeneric);

/// <summary>The result of scanning an application assembly.</summary>
public sealed record AssemblyInspection(
    Assembly Assembly,
    IReadOnlyList<Type> Types,
    IReadOnlyList<HandlerInfo> Handlers,
    IReadOnlyList<string> Warnings);

/// <summary>Loads and scans application assemblies for CQRS contracts.</summary>
public static class AssemblyInspector {
    /// <summary>Loads an assembly from a path and inspects it.</summary>
    public static AssemblyInspection Inspect(string assemblyPath) {
        ArgumentException.ThrowIfNullOrWhiteSpace(assemblyPath);

        var fullPath = Path.GetFullPath(assemblyPath);
        if(!File.Exists(fullPath)) {
            throw new FileNotFoundException($"Assembly not found: {fullPath}", fullPath);
        }

        var assembly = Assembly.LoadFrom(fullPath);
        return Inspect(assembly);
    }

    /// <summary>Inspects an already loaded assembly.</summary>
    public static AssemblyInspection Inspect(Assembly assembly) {
        ArgumentNullException.ThrowIfNull(assembly);

        var warnings = new List<string>();
        Type[] types;
        try {
            types = assembly.GetTypes();
        }
        catch(ReflectionTypeLoadException exception) {
            types = [.. exception.Types.Where(static type => type is not null).Select(static type => type!)];
            foreach(var loaderException in exception.LoaderExceptions.Where(static error => error is not null)) {
                warnings.Add(loaderException!.Message);
            }
        }

        var handlers = new List<HandlerInfo>();
        var seen = new HashSet<string>(StringComparer.Ordinal);

        foreach(var type in types) {
            if(type.IsInterface || type.IsAbstract) {
                continue;
            }

            foreach(var contract in type.GetInterfaces()) {
                if(!contract.IsGenericType) {
                    continue;
                }

                var definition = contract.GetGenericTypeDefinition();
                var arguments = contract.GetGenericArguments();
                if(definition == typeof(ICommandHandler<,>) && arguments.Length == 2) {
                    Add(type, arguments[0], arguments[1], "command");
                } else if(definition == typeof(ICommandHandler<>) && arguments.Length == 1) {
                    Add(type, arguments[0], null, "command");
                } else if(definition == typeof(IQueryHandler<,>) && arguments.Length == 2) {
                    Add(type, arguments[0], arguments[1], "query");
                } else if(definition == typeof(IStreamQueryHandler<,>) && arguments.Length == 2) {
                    Add(type, arguments[0], arguments[1], "stream-query");
                } else if(definition == typeof(INotificationHandler<>) && arguments.Length == 1) {
                    Add(type, arguments[0], null, "notification");
                } else if(definition == typeof(IPipelineBehavior<,>) && arguments.Length == 2) {
                    Add(type, arguments[0], arguments[1], "behavior");
                }
            }
        }

        return new AssemblyInspection(assembly, types, handlers, warnings);

        void Add(Type handlerType, Type messageType, Type? resultType, string kind) {
            var key = $"{handlerType.FullName}|{messageType.FullName}|{resultType?.FullName}|{kind}";
            if(!seen.Add(key)) {
                return;
            }

            handlers.Add(new HandlerInfo(
                handlerType,
                messageType,
                resultType,
                kind,
                handlerType.IsGenericTypeDefinition || messageType.IsGenericTypeDefinition));
        }
    }

    /// <summary>Returns handlers whose message matches the supplied type name.</summary>
    public static IReadOnlyList<HandlerInfo> HandlersFor(AssemblyInspection inspection, string messageTypeName) {
        ArgumentNullException.ThrowIfNull(inspection);
        ArgumentException.ThrowIfNullOrWhiteSpace(messageTypeName);

        return [.. inspection.Handlers.Where(handler =>
            NamesMatch(handler.MessageType, messageTypeName)
            || NamesMatch(handler.HandlerType, messageTypeName))];
    }

    /// <summary>Returns whether a type name matches a simple or full name.</summary>
    public static bool NamesMatch(Type type, string name) =>
        string.Equals(type.Name, name, StringComparison.OrdinalIgnoreCase)
        || string.Equals(type.FullName, name, StringComparison.OrdinalIgnoreCase)
        || string.Equals(type.FullName, type.Namespace + "." + name, StringComparison.OrdinalIgnoreCase);
}
