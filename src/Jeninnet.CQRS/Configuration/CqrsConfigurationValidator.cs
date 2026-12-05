//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//

using Jeninnet.CQRS.DeadLetters;
using Jeninnet.CQRS.DeferredDelivery;
using Jeninnet.CQRS.Interfaces;
using Jeninnet.CQRS.Outbox;
using Jeninnet.CQRS.Scheduling;
using Jeninnet.CQRS.Serialization;
using Jeninnet.CQRS.Transports;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Jeninnet.CQRS.Configuration;

/// <summary>Validates the built service registrations for common configuration failures.</summary>
public sealed class CqrsConfigurationValidator(
    IServiceProvider provider,
    IEnumerable<ServiceDescriptor> descriptors) : ICqrsConfigurationValidator {
    private readonly IServiceProvider _provider = provider ?? throw new ArgumentNullException(nameof(provider));
    private readonly ServiceDescriptor[] _descriptors = descriptors?.ToArray() ?? throw new ArgumentNullException(nameof(descriptors));

    /// <inheritdoc />
    public ICqrsConfigurationReport Validate() {
        var findings = new List<CqrsConfigurationFinding>();
        var services = new HashSet<Type>(_descriptors.Select(static descriptor => descriptor.ServiceType));
        var hasSerializer = services.Contains(typeof(IMessageSerializer));
        var hasTransport = services.Contains(typeof(IMessageTransport));

        Require(services, typeof(ICqrsBroker), "CFG001", "broker", "Register the CQRS broker.", findings);
        Require(services, typeof(ICommandDispatcher), "CFG002", "dispatcher", "Register the command dispatcher.", findings);
        Require(services, typeof(IQueryDispatcher), "CFG003", "dispatcher", "Register the query dispatcher.", findings);

        if(!hasSerializer && (hasTransport || services.Contains(typeof(IOutboxStore)))) {
            findings.Add(new CqrsConfigurationFinding(
                "CFG010",
                CqrsConfigurationSeverity.Error,
                "serialization",
                "A transport or durable outbox is registered without an IMessageSerializer.",
                "Call AddCqrsMessageSerialization() or register a serializer."));
        }

        CheckHandlers(services, findings);
        CheckOptions(findings);

        if(hasTransport && !hasSerializer) {
            findings.Add(new CqrsConfigurationFinding("CFG020", CqrsConfigurationSeverity.Error, "transport",
                "A transport is registered without a serializer.", "Register IMessageSerializer before starting the transport."));
        }

        if(services.Contains(typeof(IDeferredStore)) && !hasSerializer) {
            findings.Add(new CqrsConfigurationFinding("CFG021", CqrsConfigurationSeverity.Warning, "deferred",
                "Deferred delivery is registered without a serializer.", "Register a serializer for durable payloads."));
        }

        if(findings.Count == 0) {
            findings.Add(new CqrsConfigurationFinding("CFG000", CqrsConfigurationSeverity.Info, "configuration",
                "The CQRS configuration is valid."));
        }

        return new CqrsConfigurationReport(findings);
    }

    private void CheckHandlers(HashSet<Type> services, List<CqrsConfigurationFinding> findings) {
        var handlers = _descriptors
            .Select(static (descriptor, index) => (Descriptor: descriptor, Contract: HandlerContractOf(descriptor.ServiceType), Index: index))
            .Where(static item => item.Contract is not null)
            .ToList();

        if(handlers.Count == 0) {
            findings.Add(new CqrsConfigurationFinding("CFG030", CqrsConfigurationSeverity.Warning, "handlers",
                "No CQRS handlers were registered.", "Run AddCqrs()/AddCqrsByReflection() after defining handlers."));
            return;
        }

        findings.Add(new CqrsConfigurationFinding("CFG031", CqrsConfigurationSeverity.Info, "handlers",
            $"{handlers.Count} handler registration(s) discovered."));

        foreach(var group in handlers
            .Where(static item => item.Contract!.Value.Single)
            .GroupBy(static item => (item.Contract!.Value.Kind, item.Contract.Value.Message))) {
            var implementations = group
                .Select(static item => item.Descriptor.ImplementationType ?? item.Descriptor.ServiceType)
                .Distinct()
                .ToList();

            if(implementations.Count > 1) {
                findings.Add(new CqrsConfigurationFinding("CFG032", CqrsConfigurationSeverity.Error, "handlers",
                    $"{group.Key.Kind} '{group.Key.Message.Name}' has {implementations.Count} handlers; only one will run.",
                    $"Keep one of: {string.Join(", ", implementations.Select(static type => type.Name))}."));
            }
        }

        foreach(var item in handlers.Where(static item => item.Contract!.Value.OpenGeneric)) {
            findings.Add(new CqrsConfigurationFinding("CFG033", CqrsConfigurationSeverity.Warning, "handlers",
                $"Handler '{item.Descriptor.ServiceType.Name}' is an open generic registration.", "Close the registration with a request type."));
        }

        using var scope = _provider.CreateScope();
        foreach(var item in handlers.Where(static item => !item.Contract!.Value.OpenGeneric)) {
            try {
                if(scope.ServiceProvider.GetService(item.Descriptor.ServiceType) is null) {
                    findings.Add(new CqrsConfigurationFinding("CFG034", CqrsConfigurationSeverity.Error, "handlers",
                        $"Handler '{item.Descriptor.ServiceType.Name}' cannot be resolved.",
                        "Check its constructor dependencies and lifetime."));
                }
            }
            catch(Exception exception) {
                findings.Add(new CqrsConfigurationFinding("CFG035", CqrsConfigurationSeverity.Error, "handlers",
                    $"Handler '{item.Descriptor.ServiceType.Name}' failed to resolve: {exception.Message}",
                    "Fix the constructor dependency chain."));
            }
        }
    }

    private void CheckOptions(List<CqrsConfigurationFinding> findings) {
        foreach(var descriptor in _descriptors.Where(static descriptor =>
            descriptor.ServiceType.IsGenericType
            && descriptor.ServiceType.GetGenericTypeDefinition() == typeof(IValidateOptions<>))) {
            var optionsType = descriptor.ServiceType.GetGenericArguments()[0];
            if(optionsType.ContainsGenericParameters) {
                continue;
            }

            try {
                var optionsInterface = typeof(IOptions<>).MakeGenericType(optionsType);
                var options = _provider.GetService(optionsInterface);
                _ = optionsInterface.GetProperty("Value")?.GetValue(options);
            }
            catch(OptionsValidationException exception) {
                AddOptionFailures(findings, optionsType, exception);
            }
            catch(System.Reflection.TargetInvocationException exception) when(exception.InnerException is OptionsValidationException optionsException) {
                AddOptionFailures(findings, optionsType, optionsException);
            }
            catch(Exception exception) {
                findings.Add(new CqrsConfigurationFinding("CFG041", CqrsConfigurationSeverity.Error, "options",
                    $"{optionsType.Name}: {exception.Message}", "Fix the options registration."));
            }
        }
    }

    private static void AddOptionFailures(List<CqrsConfigurationFinding> findings, Type optionsType, OptionsValidationException exception) {
        foreach(var failure in exception.Failures) {
            findings.Add(new CqrsConfigurationFinding("CFG040", CqrsConfigurationSeverity.Error, "options",
                $"{optionsType.Name}: {failure}", "Fix the option value or its validator."));
        }
    }

    private static void Require(HashSet<Type> services, Type serviceType, string code, string area, string fix, List<CqrsConfigurationFinding> findings) {
        if(!services.Contains(serviceType)) {
            findings.Add(new CqrsConfigurationFinding(code, CqrsConfigurationSeverity.Error, area,
                $"Required service '{serviceType.Name}' is not registered.", fix));
        }
    }

    private static (string Kind, Type Message, bool Single, bool OpenGeneric)? HandlerContractOf(Type serviceType) {
        if(!serviceType.IsGenericType) {
            return null;
        }

        var definition = serviceType.GetGenericTypeDefinition();
        var arguments = serviceType.GetGenericArguments();
        var open = serviceType.ContainsGenericParameters;

        if(definition == typeof(ICommandHandler<,>) && arguments.Length == 2) {
            return ("command", arguments[0], true, open);
        }

        if(definition == typeof(ICommandHandler<>) && arguments.Length == 1) {
            return ("command", arguments[0], true, open);
        }

        if(definition == typeof(IQueryHandler<,>) && arguments.Length == 2) {
            return ("query", arguments[0], true, open);
        }

        if(definition == typeof(IStreamQueryHandler<,>) && arguments.Length == 2) {
            return ("stream-query", arguments[0], true, open);
        }

        if(definition == typeof(INotificationHandler<>) && arguments.Length == 1) {
            return ("notification", arguments[0], false, open);
        }

        return null;
    }
}

/// <summary>Configuration validation extension methods.</summary>
public static class CqrsConfigurationServiceCollectionExtensions {
    /// <summary>
    /// Captures the current registrations and enables configuration validation and startup logging.
    /// Call this last in the registration chain.
    /// </summary>
    public static IServiceCollection ValidateCqrs(
        this IServiceCollection services,
        Action<CqrsConfigurationValidationOptions>? configure = null) {
        Guard.NotNull(services);

        var snapshot = services.ToArray();
        services.AddOptions<CqrsConfigurationValidationOptions>();
        if(configure is not null) {
            services.Configure(configure);
        }

        services.TryAddSingleton<ICqrsConfigurationValidator>(sp =>
            new CqrsConfigurationValidator(sp, snapshot));
        services.TryAddSingleton<ICqrsConfigurationReportProvider>(sp =>
            new ServiceProviderConfigurationReportProvider(sp.GetRequiredService<ICqrsConfigurationValidator>()));
        services.AddHostedService<CqrsConfigurationValidationHostedService>();

        return services;
    }

    /// <summary>Builds a report from an already registered validator.</summary>
    public static ICqrsConfigurationReport BuildCqrsConfigurationReport(this IServiceProvider provider) {
        Guard.NotNull(provider);

        return provider.GetRequiredService<ICqrsConfigurationValidator>().Validate();
    }
}

internal sealed class ServiceProviderConfigurationReportProvider(ICqrsConfigurationValidator validator) : ICqrsConfigurationReportProvider {
    private readonly ICqrsConfigurationValidator _validator = validator ?? throw new ArgumentNullException(nameof(validator));

    public ICqrsConfigurationReport GetReport() => _validator.Validate();
}

/// <summary>Runs configuration validation during host startup.</summary>
/// <param name="validator">The configuration validator.</param>
/// <param name="options">Startup validation options.</param>
/// <param name="logger">The startup logger.</param>
public sealed class CqrsConfigurationValidationHostedService(
    ICqrsConfigurationValidator validator,
    IOptions<CqrsConfigurationValidationOptions> options,
    ILogger<CqrsConfigurationValidationHostedService> logger) : Microsoft.Extensions.Hosting.IHostedService {
    private static readonly Action<ILogger, int, Exception?> _passed =
        LoggerMessage.Define<int>(LogLevel.Information, new EventId(1, "CqrsConfigurationPassed"),
            "CQRS configuration validation passed: {Findings} finding(s).");

    private static readonly Action<ILogger, string, string, Exception?> _failed =
        LoggerMessage.Define<string, string>(LogLevel.Error, new EventId(2, "CqrsConfigurationFailed"),
            "CQRS configuration validation failed:{NewLine}{Report}");

    /// <summary>Validates the configuration and optionally fails startup.</summary>
    /// <param name="cancellationToken">Cancels startup.</param>
    /// <returns>A completed task.</returns>
    public Task StartAsync(CancellationToken cancellationToken) {
        if(!options.Value.RunOnStartup) {
            return Task.CompletedTask;
        }

        var report = validator.Validate();
        if(report.IsValid) {
            _passed(logger, report.Findings.Count, null);
        } else {
            _failed(logger, Environment.NewLine, report.ToText(), null);
            if(options.Value.FailOnStartup) {
                throw new CqrsConfigurationException(report);
            }
        }

        return Task.CompletedTask;
    }

    /// <summary>Stops the hosted service.</summary>
    /// <param name="cancellationToken">Cancels shutdown.</param>
    /// <returns>A completed task.</returns>
    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
