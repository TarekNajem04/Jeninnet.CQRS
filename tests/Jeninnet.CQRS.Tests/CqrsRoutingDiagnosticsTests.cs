//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//

using Jeninnet.CQRS.Diagnostics;
using Microsoft.Extensions.DependencyInjection;

namespace Jeninnet.CQRS.Tests;

[TestClass]
public sealed class CqrsRoutingDiagnosticsTests {
    [TestMethod]
    public void Registration_Diagnostics_Explain_Discovered_And_Missing_Handler() {
        var provider = BuildProvider();
        var diagnostics = provider.GetRequiredService<ICqrsRegistrationDiagnostics>();

        var discovered = diagnostics.Explain(typeof(PingHandler));
        var missing = diagnostics.Explain(typeof(UnregisteredHandler));

        MSTestAssertions.That(() => discovered.Registered.Should().BeTrue());
        MSTestAssertions.That(() => discovered.Registrations.Should().HaveCount(1));
        MSTestAssertions.That(() => missing.Registered.Should().BeFalse());
        MSTestAssertions.That(() => missing.Reason.Should().Contain("no matching registration"));
        MSTestAssertions.That(() => diagnostics.HandlersFor(typeof(PingCommand)).Should().HaveCount(1));
    }

    [TestMethod]
    public void Routing_Diagnostics_Explain_Local_And_Unrouted() {
        var provider = BuildProvider();
        var routing = provider.GetRequiredService<ICqrsRoutingDiagnostics>();

        var local = routing.ExplainRouting(typeof(PingCommand));
        var unrouted = routing.ExplainRouting(typeof(MissingCommand));
        var topology = routing.DescribeTopology();

        MSTestAssertions.That(() => local.Status.Should().Be("local"));
        MSTestAssertions.That(() => local.Destinations.Should().Contain(nameof(PingHandler)));
        MSTestAssertions.That(() => unrouted.Status.Should().Be("unrouted"));
        MSTestAssertions.That(() => topology.OutboxEnrolled.Should().BeTrue());
        MSTestAssertions.That(() => topology.Version.Should().Be(1));
        MSTestAssertions.That(() => topology.Components.Should().Contain("transport"));
        MSTestAssertions.That(() => topology.Components.Should().Contain("serializer"));
        MSTestAssertions.That(() => topology.Components.Should().Contain("outbox"));
        MSTestAssertions.That(() => topology.ToText().Should().Contain("handlers:"));
        MSTestAssertions.That(() => topology.ToText().Should().Contain("PingCommand"));
    }

    private static ServiceProvider BuildProvider() {
        var services = new ServiceCollection();
        services.AddTransient<ICommandHandler<PingCommand, string>, PingHandler>();
        services.AddTransient<INotificationHandler<PingNotification>, PingNotificationHandler>();
        services.AddSingleton(typeof(IMessageTransport), typeof(object));
        services.AddSingleton(typeof(IMessageSerializer), typeof(object));
        services.AddSingleton(typeof(IOutboxStore), typeof(object));
        services.AddCqrsRoutingDiagnostics();
        return services.BuildServiceProvider();
    }

    public sealed record PingCommand(string Value) : ICommand<string>;
    public sealed record PingNotification(string Value) : INotification;
    public sealed record MissingCommand(string Value) : ICommand<string>;

    public sealed class PingHandler : ICommandHandler<PingCommand, string> {
        public Task<string> HandleAsync(PingCommand command, CancellationToken cancellationToken) => Task.FromResult(command.Value);
    }

    public sealed class UnregisteredHandler : ICommandHandler<PingCommand, string> {
        public Task<string> HandleAsync(PingCommand command, CancellationToken cancellationToken) => Task.FromResult(command.Value);
    }

    public sealed class PingNotificationHandler : INotificationHandler<PingNotification> {
        public Task HandleAsync(PingNotification notification, CancellationToken cancellationToken) => Task.CompletedTask;
    }
}
