//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//

using Jeninnet.CQRS.Configuration;
using Jeninnet.CQRS.HealthChecks.Extensions;
using Jeninnet.CQRS.Serialization;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace Jeninnet.CQRS.Tests;

[TestClass]
public sealed class CqrsConfigurationHealthCheckTests {
    [TestMethod]
    public async Task Valid_Configuration_Is_Healthy() {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton<ICommandDispatcher, CommandDispatcher>();
        services.AddSingleton<IQueryDispatcher, QueryDispatcher>();
        services.AddSingleton<ICqrsBroker, CqrsBroker>();
        services.AddSingleton<IMessageSerializer, FakeSerializer>();
        services.AddTransient<ICommandHandler<HealthPing, string>, HealthPingHandler>();
        services.ValidateCqrs();
        services.AddCqrsConfigurationHealthCheck();
        await using var provider = services.BuildServiceProvider();

        var report = await provider.GetRequiredService<HealthCheckService>().CheckHealthAsync().ConfigureAwait(false);

        MSTestAssertions.That(() => report.Status.Should().Be(HealthStatus.Healthy));
    }

    [TestMethod]
    public async Task Missing_Broker_Is_Unhealthy() {
        var services = new ServiceCollection();
        services.AddLogging();
        services.ValidateCqrs();
        services.AddCqrsConfigurationHealthCheck();
        await using var provider = services.BuildServiceProvider();

        var report = await provider.GetRequiredService<HealthCheckService>().CheckHealthAsync().ConfigureAwait(false);

        MSTestAssertions.That(() => report.Status.Should().Be(HealthStatus.Unhealthy));
    }

    public sealed record HealthPing(string Value) : ICommand<string>;
    public sealed class HealthPingHandler : ICommandHandler<HealthPing, string> {
        public Task<string> HandleAsync(HealthPing command, CancellationToken cancellationToken) => Task.FromResult(command.Value);
    }

    private sealed class FakeSerializer : IMessageSerializer {
        public string ContentType => "application/json";
        public byte[] Serialize(object message, Type messageType) => [];
        public object? Deserialize(ReadOnlySpan<byte> payload, Type messageType) => null;
    }
}
