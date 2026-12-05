//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//

using Jeninnet.CQRS.Configuration;
using Jeninnet.CQRS.Serialization;
using Jeninnet.CQRS.Transports;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Jeninnet.CQRS.Tests;

[TestClass]
public sealed class CqrsConfigurationValidatorTests {
    [TestMethod]
    public void Valid_Host_Reports_Ok() {
        var provider = BuildValidHost();
        var report = provider.GetRequiredService<ICqrsConfigurationValidator>().Validate();

        MSTestAssertions.That(() => report.IsValid.Should().BeTrue());
        MSTestAssertions.That(() => report.Findings.Should().Contain(finding => finding.Code == "CFG031"));
    }

    [TestMethod]
    public void Transport_Without_Serializer_Reports_Error() {
        var services = new ServiceCollection();
        services.AddSingleton<ICommandDispatcher, CommandDispatcher>();
        services.AddSingleton<IQueryDispatcher, QueryDispatcher>();
        services.AddSingleton<ICqrsBroker, CqrsBroker>();
        services.AddSingleton(typeof(IMessageTransport), typeof(object));
        services.ValidateCqrs();
        var report = services.BuildServiceProvider().GetRequiredService<ICqrsConfigurationValidator>().Validate();

        MSTestAssertions.That(() => report.IsValid.Should().BeFalse());
        MSTestAssertions.That(() => report.Findings.Should().Contain(finding => finding.Code == "CFG010"));
    }

    [TestMethod]
    public void Duplicate_Handler_Reports_Error() {
        var services = new ServiceCollection();
        services.AddSingleton<ICommandDispatcher, CommandDispatcher>();
        services.AddSingleton<IQueryDispatcher, QueryDispatcher>();
        services.AddSingleton<ICqrsBroker, CqrsBroker>();
        services.AddSingleton<IMessageSerializer, FakeSerializer>();
        services.AddTransient<ICommandHandler<PingCommand, string>, PingHandler>();
        services.AddTransient<ICommandHandler<PingCommand, string>, SecondPingHandler>();
        services.ValidateCqrs();
        var report = services.BuildServiceProvider().GetRequiredService<ICqrsConfigurationValidator>().Validate();

        MSTestAssertions.That(() => report.Findings.Should().Contain(finding => finding.Code == "CFG032"));
    }

    [TestMethod]
    public void Invalid_Options_Reports_Error_With_Path() {
        var services = BuildValidHostServices();
        services.Configure<BadOptions>(options => options.Value = "bad");
        services.AddSingleton<IValidateOptions<BadOptions>, BadOptionsValidator>();
        services.ValidateCqrs();
        var provider = services.BuildServiceProvider();
        var report = provider.GetRequiredService<ICqrsConfigurationValidator>().Validate();

        MSTestAssertions.That(() => report.Findings.Should().Contain(finding => finding.Code == "CFG040" && finding.Message.Contains(nameof(BadOptions))));
    }

    [TestMethod]
    public void Redaction_Removes_Secret_Values() {
        var redacted = CqrsConfigurationRedaction.Redact("Server=x;Password=hunter2;Token=abc");

        MSTestAssertions.That(() => redacted.Should().NotContain("hunter2"));
        MSTestAssertions.That(() => redacted.Should().NotContain("abc"));
    }

    private static ServiceProvider BuildValidHost() {
        var services = BuildValidHostServices();
        services.ValidateCqrs();
        return services.BuildServiceProvider();
    }

    private static ServiceCollection BuildValidHostServices() {
        var services = new ServiceCollection();
        services.AddSingleton<ICommandDispatcher, CommandDispatcher>();
        services.AddSingleton<IQueryDispatcher, QueryDispatcher>();
        services.AddSingleton<ICqrsBroker, CqrsBroker>();
        services.AddSingleton<IMessageSerializer, FakeSerializer>();
        services.AddTransient<ICommandHandler<PingCommand, string>, PingHandler>();
        return services;
    }

    public sealed record PingCommand(string Value) : ICommand<string>;
    public sealed class PingHandler : ICommandHandler<PingCommand, string> {
        public Task<string> HandleAsync(PingCommand command, CancellationToken cancellationToken) => Task.FromResult(command.Value);
    }
    public sealed class SecondPingHandler : ICommandHandler<PingCommand, string> {
        public Task<string> HandleAsync(PingCommand command, CancellationToken cancellationToken) => Task.FromResult(command.Value);
    }

    public sealed class BadOptions {
        public string Value { get; set; } = string.Empty;
    }

    public sealed class BadOptionsValidator : IValidateOptions<BadOptions> {
        public ValidateOptionsResult Validate(string? name, BadOptions options) =>
            options.Value == "bad" ? ValidateOptionsResult.Fail("Value must not be 'bad'.") : ValidateOptionsResult.Success;
    }

    private sealed class FakeSerializer : IMessageSerializer {
        public string ContentType => "application/json";
        public byte[] Serialize(object message, Type messageType) => [];
        public object? Deserialize(ReadOnlySpan<byte> payload, Type messageType) => null;
    }
}
