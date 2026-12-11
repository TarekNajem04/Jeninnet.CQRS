//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//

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

    [TestMethod]
    public void Missing_Core_Services_Report_Required_And_No_Handlers() {
        var services = new ServiceCollection();
        services.ValidateCqrs();
        var report = services.BuildServiceProvider().GetRequiredService<ICqrsConfigurationValidator>().Validate();

        MSTestAssertions.That(() => report.Findings.Should().Contain(finding => finding.Code == "CFG001"));
        MSTestAssertions.That(() => report.Findings.Should().Contain(finding => finding.Code == "CFG002"));
        MSTestAssertions.That(() => report.Findings.Should().Contain(finding => finding.Code == "CFG003"));
        MSTestAssertions.That(() => report.Findings.Should().Contain(finding => finding.Code == "CFG030"));
    }

    [TestMethod]
    public void Deferred_Without_Serializer_Reports_Warning() {
        var descriptors = new List<ServiceDescriptor> {
            ServiceDescriptor.Singleton<ICqrsBroker, CqrsBroker>(),
            ServiceDescriptor.Singleton<ICommandDispatcher, CommandDispatcher>(),
            ServiceDescriptor.Singleton<IQueryDispatcher, QueryDispatcher>(),
            ServiceDescriptor.Singleton(typeof(IDeferredStore), typeof(object)),
        };
        using var provider = new ServiceCollection().BuildServiceProvider();
        var report = new CqrsConfigurationValidator(provider, descriptors).Validate();

        MSTestAssertions.That(() => report.Findings.Should().Contain(finding => finding.Code == "CFG021"));
    }

    [TestMethod]
    public void Unresolvable_Handler_Reports_Error() {
        var services = BuildValidHostServices();
        services.AddTransient<ICommandHandler<PingCommand, string>, HandlerWithMissingDependency>();
        services.ValidateCqrs();
        var report = services.BuildServiceProvider().GetRequiredService<ICqrsConfigurationValidator>().Validate();

        MSTestAssertions.That(() => report.Findings.Should().Contain(finding => finding.Code == "CFG035"));
    }

    [TestMethod]
    public void Null_Handler_Resolution_Reports_Error() {
        var services = BuildValidHostServices();
        services.AddTransient<ICommandHandler<PingCommand, string>>(_ => null!);
        services.ValidateCqrs();
        var report = services.BuildServiceProvider().GetRequiredService<ICqrsConfigurationValidator>().Validate();

        MSTestAssertions.That(() => report.Findings.Should().Contain(finding => finding.Code == "CFG034"));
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

    public interface IMissingDependency;

    private sealed class HandlerWithMissingDependency(IMissingDependency dependency) : ICommandHandler<PingCommand, string> {
        private readonly IMissingDependency _dependency = dependency;

        public Task<string> HandleAsync(PingCommand command, CancellationToken cancellationToken) =>
            Task.FromResult($"{_dependency}:{command.Value}");
    }

    private sealed class FakeSerializer : IMessageSerializer {
        public string ContentType => "application/json";
        public byte[] Serialize(object message, Type messageType) => [];
        public object? Deserialize(ReadOnlySpan<byte> payload, Type messageType) => null;
    }
}
