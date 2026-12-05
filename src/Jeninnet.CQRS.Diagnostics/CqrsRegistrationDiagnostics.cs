//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//

using Jeninnet.CQRS.Scheduling;
using Jeninnet.CQRS.Serialization;
using Jeninnet.CQRS.Transports;
using Microsoft.Extensions.DependencyInjection;

namespace Jeninnet.CQRS.Diagnostics;

/// <summary>Registration diagnostics over a service-collection snapshot.</summary>
public sealed class CqrsRegistrationDiagnostics : ICqrsRegistrationDiagnostics {
    private readonly IReadOnlyList<CqrsHandlerRegistration> _handlers;

    /// <summary>Initializes diagnostics over the supplied registrations.</summary>
    public CqrsRegistrationDiagnostics(IEnumerable<ServiceDescriptor> descriptors) {
        Guard.NotNull(descriptors);

        var handlers = new List<CqrsHandlerRegistration>();
        var order = 0;
        foreach(var descriptor in descriptors) {
            var contract = ContractOf(descriptor.ServiceType);
            if(contract is null) {
                continue;
            }

            var handlerType = descriptor.ImplementationType ?? descriptor.ServiceType;
            handlers.Add(new CqrsHandlerRegistration(
                contract.Value.Message.Name,
                handlerType.Name,
                contract.Value.Kind,
                descriptor.Lifetime.ToString(),
                order++,
                descriptor.ServiceType.ContainsGenericParameters || handlerType.ContainsGenericParameters));
        }

        _handlers = handlers;
    }

    /// <inheritdoc />
    public IReadOnlyList<CqrsHandlerRegistration> Handlers => _handlers;

    /// <inheritdoc />
    public IReadOnlyList<CqrsHandlerRegistration> HandlersFor(Type messageType) {
        Guard.NotNull(messageType);

        return [.. _handlers.Where(handler => string.Equals(handler.MessageType, messageType.Name, StringComparison.Ordinal))];
    }

    /// <inheritdoc />
    public CqrsHandlerMatch Explain(Type candidateType) {
        Guard.NotNull(candidateType);

        var matches = _handlers
            .Where(handler => string.Equals(handler.HandlerType, candidateType.Name, StringComparison.Ordinal))
            .ToList();

        if(matches.Count > 0) {
            return new CqrsHandlerMatch(candidateType.Name, true, $"matched {matches.Count} registration(s) in the service collection.", matches, "service-collection");
        }

        var contracts = candidateType.GetInterfaces()
            .Where(static type => type.IsGenericType && ContractOf(type) is not null)
            .Select(static type => type.Name)
            .Distinct(StringComparer.Ordinal)
            .ToList();

        if(candidateType.IsAbstract) {
            return new CqrsHandlerMatch(candidateType.Name, false, "abstract types are skipped by the generator.", [], "generator:concrete-type");
        }

        if(candidateType.IsGenericTypeDefinition) {
            return new CqrsHandlerMatch(candidateType.Name, false, "open generic types are skipped by the generator.", [], "generator:closed-type");
        }

        if(candidateType.IsNested) {
            return new CqrsHandlerMatch(candidateType.Name, false, "nested types are skipped by the generator.", [], "generator:top-level-type");
        }

        return contracts.Count == 0
            ? new CqrsHandlerMatch(candidateType.Name, false, "does not implement a CQRS handler contract.", [], "generator:handler-interface-or-convention")
            : new CqrsHandlerMatch(candidateType.Name, false, $"implements {string.Join(", ", contracts)} but no matching registration was found in the service collection; check the generated registration and any custom include/exclude registration.", [], "generator:handler-interface");
    }

    private static (string Kind, Type Message, Type? Result)? ContractOf(Type serviceType) {
        if(!serviceType.IsGenericType) {
            return null;
        }

        var definition = serviceType.GetGenericTypeDefinition();
        var arguments = serviceType.GetGenericArguments();

        if(definition == typeof(ICommandHandler<,>) && arguments.Length == 2) {
            return ("command", arguments[0], arguments[1]);
        }

        if(definition == typeof(ICommandHandler<>) && arguments.Length == 1) {
            return ("command", arguments[0], null);
        }

        if(definition == typeof(IQueryHandler<,>) && arguments.Length == 2) {
            return ("query", arguments[0], arguments[1]);
        }

        if(definition == typeof(IStreamQueryHandler<,>) && arguments.Length == 2) {
            return ("stream-query", arguments[0], arguments[1]);
        }

        if(definition == typeof(INotificationHandler<>) && arguments.Length == 1) {
            return ("notification", arguments[0], null);
        }

        if(definition == typeof(IPipelineBehavior<,>) && arguments.Length == 2) {
            return ("behavior", arguments[0], arguments[1]);
        }

        return null;
    }
}

/// <summary>Routing diagnostics over a service-collection snapshot.</summary>
public sealed class CqrsRoutingDiagnostics : ICqrsRoutingDiagnostics {
    private readonly CqrsRegistrationDiagnostics _registrations;
    private readonly IReadOnlyList<string> _components;
    private readonly bool _outboxEnrolled;

    /// <summary>Initializes diagnostics over the supplied registrations.</summary>
    public CqrsRoutingDiagnostics(IEnumerable<ServiceDescriptor> descriptors) {
        Guard.NotNull(descriptors);

        var snapshot = descriptors.ToArray();
        _registrations = new CqrsRegistrationDiagnostics(snapshot);
        _components = DescribeComponents(snapshot);
        _outboxEnrolled = snapshot.Any(static descriptor => descriptor.ServiceType == typeof(IOutboxStore));
    }

    /// <inheritdoc />
    public IReadOnlyList<CqrsRouteExplanation> PreviewSubscriptions(Type messageType) {
        Guard.NotNull(messageType);

        return PreviewSubscriptions(messageType.Name);
    }

    /// <inheritdoc />
    public CqrsRouteExplanation ExplainRouting(Type messageType) {
        Guard.NotNull(messageType);

        return ExplainRouting(messageType.Name);
    }

    /// <inheritdoc />
    public CqrsTopologySummary DescribeTopology() {
        var messageTypes = _registrations.Handlers
            .Select(static handler => handler.MessageType)
            .Distinct(StringComparer.Ordinal)
            .OrderBy(static name => name, StringComparer.Ordinal)
            .ToList();

        var routes = messageTypes.Select(ExplainRouting).ToList();
        return new CqrsTopologySummary(_registrations.Handlers, routes, _components, _outboxEnrolled);
    }

    private IReadOnlyList<CqrsRouteExplanation> PreviewSubscriptions(string messageName) {
        var handlers = _registrations.Handlers.Where(handler => string.Equals(handler.MessageType, messageName, StringComparison.Ordinal)).ToList();
        if(handlers.Count == 0) {
            return [new CqrsRouteExplanation(
                messageName,
                "unrouted",
                [],
                ["IServiceCollection: no matching handler registration"],
                ["assembly scan (not used; registration graph is authoritative)"],
                "no local handler was registered for this message type.")];
        }

        return [.. handlers.Select(handler => new CqrsRouteExplanation(
            messageName,
            "local",
            [handler.HandlerType],
            [$"IServiceCollection: {handler.Kind} {handler.HandlerType}"],
            ["assembly scan (not used; registration graph is authoritative)"],
            "local handler registration."))];
    }

    private CqrsRouteExplanation ExplainRouting(string messageName) {
        var routes = PreviewSubscriptions(messageName);
        if(routes.Count == 0 || (routes.Count == 1 && routes[0].Status == "unrouted")) {
            return routes.Count == 0
                ? new CqrsRouteExplanation(
                    messageName,
                    "unrouted",
                    [],
                    ["IServiceCollection"],
                    ["assembly scan (not used; registration graph is authoritative)"],
                    "no local handler was registered for this message type.")
                : routes[0];
        }

        var destinations = routes.SelectMany(static route => route.Destinations).Distinct(StringComparer.Ordinal).ToList();
        var status = routes.Count > 1 ? "local-multiple" : "local";
        return new CqrsRouteExplanation(
            messageName,
            status,
            destinations,
            ["IServiceCollection"],
            ["assembly scan (not used; registration graph is authoritative)"],
            routes[0].Reason);
    }

    private static IReadOnlyList<string> DescribeComponents(IEnumerable<ServiceDescriptor> descriptors) {
        var components = new List<string>();
        foreach(var descriptor in descriptors) {
            var name = descriptor.ServiceType.Name;
            if(descriptor.ServiceType == typeof(IMessageTransport)) {
                components.Add("transport");
            } else if(descriptor.ServiceType == typeof(IMessageSerializer)) {
                components.Add("serializer");
            } else if(descriptor.ServiceType == typeof(IOutboxStore)) {
                components.Add("outbox");
            } else if(descriptor.ServiceType == typeof(IDeadLetterStore)) {
                components.Add("dead-letter");
            } else if(descriptor.ServiceType == typeof(IMessageScheduler)) {
                components.Add("scheduler");
            } else if(name.Contains("SagaStore", StringComparison.Ordinal)) {
                components.Add("saga");
            } else if(name.Contains("NotificationPublisher", StringComparison.Ordinal)) {
                components.Add("notification-publisher");
            }
        }

        return [.. components.Distinct(StringComparer.Ordinal).OrderBy(static name => name, StringComparer.Ordinal)];
    }

}

/// <summary>Registers routing diagnostics over a service-collection snapshot.</summary>
public static class CqrsRoutingDiagnosticsServiceCollectionExtensions {
    /// <summary>
    /// Captures the current registrations and registers the diagnostics services.
    /// Call this after handlers and transports are registered.
    /// </summary>
    public static IServiceCollection AddCqrsRoutingDiagnostics(this IServiceCollection services) {
        Guard.NotNull(services);

        var snapshot = services.ToArray();
        services.TryAddSingleton<ICqrsRegistrationDiagnostics>(new CqrsRegistrationDiagnostics(snapshot));
        services.TryAddSingleton<ICqrsRoutingDiagnostics>(new CqrsRoutingDiagnostics(snapshot));

        return services;
    }
}
