//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//
namespace Jeninnet.CQRS.Tests;

/// <summary>
/// Regression coverage for the dispatcher lifetime contract: a request scope must flow through
/// the broker, dispatchers, pipeline behaviors, and handlers without capturing the root provider.
/// </summary>
[TestClass]
public sealed class DispatcherLifetimeTests {
    [TestMethod]
    public async Task RequestScope_FlowsThroughBrokerAndScopedHandlerDependencyAsync() {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddScoped<ScopedDependency>();
        services.AddScoped<ICommandHandler<ScopedCommand, string>, ScopedHandler>();
        services.AddCqrsSourceGenerated(static _ => { });

        await using var provider = services.BuildServiceProvider(new ServiceProviderOptions {
            ValidateOnBuild = true,
            ValidateScopes = true
        });
        await using var scope = provider.CreateAsyncScope();

        var broker = scope.ServiceProvider.GetRequiredService<ICqrsBroker>();
        var result = await broker.DispatchAsync<ScopedCommand, string>(
            new ScopedCommand("scope-test"),
            CancellationToken.None);

        MSTestAssertions.That(() => result.Should().Be("scope-test"));
    }

    [TestMethod]
    public async Task RequestScope_DoesNotCaptureScopedOutboxPublisherAsync() {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddScoped<ScopedDependency>();
        services.AddScoped<ICommandHandler<ScopedCommand, string>, ScopedHandler>();
        services.AddCqrsSourceGenerated(static _ => { });
        services.AddCqrsNotificationOutbox();

        await using var provider = services.BuildServiceProvider(new ServiceProviderOptions {
            ValidateOnBuild = true,
            ValidateScopes = true
        });
        await using var scope = provider.CreateAsyncScope();

        var broker = scope.ServiceProvider.GetRequiredService<ICqrsBroker>();
        var result = await broker.DispatchAsync<ScopedCommand, string>(
            new ScopedCommand("outbox-scope"),
            CancellationToken.None);

        MSTestAssertions.That(() => result.Should().Be("outbox-scope"));
    }

    [TestMethod]
    public void CqrsOptions_DefaultPipelineBehaviorsAreNeverNull() {
        var options = new Jeninnet.CQRS.Configurations.CqrsOptions();

        MSTestAssertions.That(() => options.PipelineBehaviors.Should().NotBeNull());
    }

    [TestMethod]
    public void DuplicateRegistration_DoesNotDuplicateDispatchersOrBuiltInBehaviors() {
        var services = new ServiceCollection();

        services.AddCqrsSourceGenerated(static _ => { });
        services.AddCqrsSourceGenerated(static _ => { });

        MSTestAssertions.That(() => services.Count(
            static descriptor => descriptor.ServiceType == typeof(ICqrsBroker)).Should().Be(1));
        MSTestAssertions.That(() => services.Count(
            static descriptor => descriptor.ServiceType == typeof(IPipelineBehavior<,>) &&
                                 descriptor.ImplementationType == typeof(LoggingBehavior<,>)).Should().Be(1));
        MSTestAssertions.That(() => services.Count(
            static descriptor => descriptor.ServiceType == typeof(IPipelineBehavior<,>) &&
                                 descriptor.ImplementationType == typeof(TransactionBehavior<,>)).Should().Be(1));
    }

    private sealed record ScopedCommand(string Value) : ICommand<string>;

    private sealed class ScopedDependency {
        public string Id { get; } = Guid.NewGuid().ToString("N");
    }

    private sealed class ScopedHandler(ScopedDependency dependency) : ICommandHandler<ScopedCommand, string> {
        public Task<string> HandleAsync(ScopedCommand command, CancellationToken cancellationToken) =>
            Task.FromResult(dependency.Id.Length == 32 ? command.Value : "invalid-scope");
    }
}
