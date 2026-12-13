//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//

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
        var types = GetTypes(assembly, warnings);

        var handlers = new List<HandlerInfo>();
        var seen = new HashSet<string>(StringComparer.Ordinal);

        foreach(var type in types) {
            if(type.IsInterface || type.IsAbstract) {
                continue;
            }

            foreach(var contract in type.GetInterfaces()) {
                if(DescribeContract(contract) is { } descriptor) {
                    Add(type, descriptor.Message, descriptor.Result, descriptor.Kind);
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

    private static Type[] GetTypes(Assembly assembly, List<string> warnings) {
        try {
            return assembly.GetTypes();
        }
        catch(ReflectionTypeLoadException exception) {
            warnings.AddRange(exception.LoaderExceptions.OfType<Exception>().Select(static error => error.Message));

            return [.. exception.Types.OfType<Type>()];
        }
    }

    private static (Type Message, Type? Result, string Kind)? DescribeContract(Type contract) {
        if(!contract.IsGenericType) {
            return null;
        }

        var definition = contract.GetGenericTypeDefinition();
        var arguments = contract.GetGenericArguments();

        if(definition == typeof(ICommandHandler<,>) && arguments.Length == 2) {
            return (arguments[0], arguments[1], "command");
        }

        if(definition == typeof(ICommandHandler<>) && arguments.Length == 1) {
            return (arguments[0], null, "command");
        }

        if(definition == typeof(IQueryHandler<,>) && arguments.Length == 2) {
            return (arguments[0], arguments[1], "query");
        }

        if(definition == typeof(IStreamQueryHandler<,>) && arguments.Length == 2) {
            return (arguments[0], arguments[1], "stream-query");
        }

        if(definition == typeof(INotificationHandler<>) && arguments.Length == 1) {
            return (arguments[0], null, "notification");
        }

        if(definition == typeof(IPipelineBehavior<,>) && arguments.Length == 2) {
            return (arguments[0], arguments[1], "behavior");
        }

        return null;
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
