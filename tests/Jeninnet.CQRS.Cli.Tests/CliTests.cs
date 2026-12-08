//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//

namespace Jeninnet.CQRS.Cli.Tests;

[TestClass]
public sealed class CliTests {
    [TestMethod]
    public void CommandLine_Parses_Options_And_Arguments() {
        var options = CommandLine.Parse(["describe-routing", "PlaceOrder", "--assembly", "app.dll", "--json", "--explain", "--timeout", "12"]);

        MSTestAssertions.That(() => options.Command.Should().Be("describe-routing"));
        MSTestAssertions.That(() => options.Arguments.Should().Equal(["PlaceOrder"]));
        MSTestAssertions.That(() => options.AssemblyPath.Should().Be("app.dll"));
        MSTestAssertions.That(() => options.Json.Should().BeTrue());
        MSTestAssertions.That(() => options.Explain.Should().BeTrue());
        MSTestAssertions.That(() => options.Timeout.Should().Be(TimeSpan.FromSeconds(12)));
    }

    [TestMethod]
    public void CommandLine_Unknown_Option_Throws() {
        var thrown = Capture(() => CommandLine.Parse(["doctor", "--wat"]));

        MSTestAssertions.That(() => thrown.Should().BeOfType<CliUsageException>());
    }

    [TestMethod]
    public void CommandLine_Confirm_And_DryRun_Are_Mutually_Exclusive_In_Any_Order() {
        var dryFirst = Capture(() => CommandLine.Parse(["outbox", "purge", "--dry-run", "--confirm"]));
        var confirmFirst = Capture(() => CommandLine.Parse(["outbox", "purge", "--confirm", "--dry-run"]));

        MSTestAssertions.That(() => dryFirst.Should().BeOfType<CliUsageException>());
        MSTestAssertions.That(() => confirmFirst.Should().BeOfType<CliUsageException>());
    }

    [TestMethod]
    public void Inspector_Discovers_Command_And_Notification_Handlers() {
        var inspection = AssemblyInspector.Inspect(typeof(CliTests).Assembly);

        MSTestAssertions.That(() => inspection.Handlers.Should().Contain(handler => handler.HandlerType == typeof(TestCommandHandler) && handler.Kind == "command"));
        MSTestAssertions.That(() => inspection.Handlers.Should().Contain(handler => handler.HandlerType == typeof(TestNotificationHandler) && handler.Kind == "notification"));
    }

    [TestMethod]
    public void Doctor_Json_Reports_Success() {
        var output = new StringWriter();
        var error = new StringWriter();

        var exit = CliRunner.Run(["doctor", "--assembly", typeof(CliTests).Assembly.Location, "--json"], output, error);

        MSTestAssertions.That(() => exit.Should().Be(0));
        using var document = JsonDocument.Parse(output.ToString());
        MSTestAssertions.That(() => document.RootElement.GetProperty("schemaVersion").GetInt32().Should().Be(1));
        MSTestAssertions.That(() => document.RootElement.GetProperty("ok").GetBoolean().Should().BeTrue());
        MSTestAssertions.That(() => document.RootElement.GetProperty("handlers").GetInt32().Should().BeGreaterThan(0));
    }

    [TestMethod]
    public void DescribeRouting_All_Includes_Transport_Route() {
        var output = new StringWriter();
        var error = new StringWriter();

        var exit = CliRunner.Run(["describe-routing", "--all", "--assembly", typeof(CliTests).Assembly.Location, "--json"], output, error);

        MSTestAssertions.That(() => exit.Should().Be(0));
        using var document = JsonDocument.Parse(output.ToString());
        MSTestAssertions.That(() => document.RootElement.GetProperty("schemaVersion").GetInt32().Should().Be(1));
        MSTestAssertions.That(() => document.RootElement.GetProperty("routingDiagnosticsAvailable").GetBoolean().Should().BeTrue());
        var routes = document.RootElement.GetProperty("routes");
        MSTestAssertions.That(() => routes.EnumerateArray().Any(route => route.GetProperty("status").GetString() == "transport").Should().BeTrue());
    }

    [TestMethod]
    public void DescribeHandlers_Explains_Discovered_And_Missing() {
        var output = new StringWriter();
        var error = new StringWriter();

        var exit = CliRunner.Run(["describe-handlers", "TestCommand", "--assembly", typeof(CliTests).Assembly.Location, "--json"], output, error);

        MSTestAssertions.That(() => exit.Should().Be(0));
        using var document = JsonDocument.Parse(output.ToString());
        var discovered = document.RootElement.GetProperty("discovered");
        MSTestAssertions.That(() => discovered.GetArrayLength().Should().Be(1));
        MSTestAssertions.That(() => discovered[0].GetProperty("handler").GetString().Should().Be(nameof(TestCommandHandler)));
    }

    [TestMethod]
    public void Describe_Uses_Application_Diagnostics_Provider() {
        var output = new StringWriter();
        var error = new StringWriter();

        var exit = CliRunner.Run(["describe", "--assembly", typeof(CliTests).Assembly.Location, "--json"], output, error);

        MSTestAssertions.That(() => exit.Should().Be(0));
        using var document = JsonDocument.Parse(output.ToString());
        MSTestAssertions.That(() => document.RootElement.GetProperty("diagnosticsAvailable").GetBoolean().Should().BeTrue());
        MSTestAssertions.That(() => document.RootElement.GetProperty("application").GetString().Should().Be("CliTests"));
        MSTestAssertions.That(() => document.RootElement.GetProperty("components").GetArrayLength().Should().Be(1));
    }

    [TestMethod]
    public void CheckEnv_With_Diagnostics_Reports_Components() {
        var output = new StringWriter();
        var error = new StringWriter();

        var exit = CliRunner.Run(["check-env", "--assembly", typeof(CliTests).Assembly.Location, "--json"], output, error);

        MSTestAssertions.That(() => exit.Should().Be(0));
        using var document = JsonDocument.Parse(output.ToString());
        MSTestAssertions.That(() => document.RootElement.GetProperty("schemaVersion").GetInt32().Should().Be(1));
        MSTestAssertions.That(() => document.RootElement.GetProperty("ok").GetBoolean().Should().BeTrue());
        MSTestAssertions.That(() => document.RootElement.GetProperty("diagnostics").GetProperty("components").GetArrayLength().Should().Be(1));
        MSTestAssertions.That(() => document.RootElement.GetProperty("configuration").GetProperty("isValid").GetBoolean().Should().BeTrue());
    }

    [TestMethod]
    public void Codegen_Endpoint_Preview_Emits_Endpoint_Line() {
        var output = new StringWriter();
        var error = new StringWriter();

        var exit = CliRunner.Run(["codegen", "preview", "endpoint", "--assembly", typeof(CliTests).Assembly.Location], output, error);

        MSTestAssertions.That(() => exit.Should().Be(0));
        MSTestAssertions.That(() => output.ToString().Should().Contain("MapCqrsCommand<TestCommand, String>(\"/api/TestCommand\", \"POST\");"));
    }

    [TestMethod]
    public void Codegen_Preview_Emits_Handler_Registrations() {
        var output = new StringWriter();
        var error = new StringWriter();

        var exit = CliRunner.Run(["codegen", "preview", "handler", "--assembly", typeof(CliTests).Assembly.Location], output, error);

        MSTestAssertions.That(() => exit.Should().Be(0));
        MSTestAssertions.That(() => output.ToString().Should().Contain("ICommandHandler<TestCommand, String>"));
        MSTestAssertions.That(() => output.ToString().Should().Contain("TestCommandHandler"));
    }

    private static Exception? Capture(Action action) {
        try {
            action();
            return null;
        }
        catch(Exception exception) {
            return exception;
        }
    }

    public sealed record TestCommand(string Value) : ICommand<string>;
    public sealed record TestNotification(string Value) : INotification;

    public sealed class TestCommandHandler : ICommandHandler<TestCommand, string> {
        public Task<string> HandleAsync(TestCommand command, CancellationToken cancellationToken) => Task.FromResult(command.Value);
    }

    public sealed class TestNotificationHandler : INotificationHandler<TestNotification> {
        public Task HandleAsync(TestNotification notification, CancellationToken cancellationToken) => Task.CompletedTask;
    }

    public sealed class TestDiagnostics : ICqrsApplicationDiagnostics, ICqrsRoutingDiagnostics, ICqrsConfigurationReportProvider {
        private static readonly CqrsHandlerRegistration _registration = new(nameof(TestCommand), nameof(TestCommandHandler), "command", "Transient", 0);
        private static readonly CqrsRouteExplanation _route = new(nameof(TestCommand), "local", [nameof(TestCommandHandler)], ["IServiceCollection"], []);

        public CqrsApplicationDescription Describe() => new(
            "CliTests",
            [new CqrsDiagnosticHandler(nameof(TestCommandHandler), nameof(TestCommand), "String", "command")],
            [
                new CqrsDiagnosticRoute(nameof(TestCommand), "local", [nameof(TestCommandHandler)]),
                new CqrsDiagnosticRoute("RemoteCommand", "transport", ["TestTransport"], "Runtime rider route."),
            ],
            [new CqrsDiagnosticComponent("TestTransport", "transport", "registered")],
            []);

        public IReadOnlyList<CqrsRouteExplanation> PreviewSubscriptions(Type messageType) => [ExplainRouting(messageType)];
        public CqrsRouteExplanation ExplainRouting(Type messageType) => messageType == typeof(TestCommand) ? _route : new CqrsRouteExplanation(messageType.Name, "unrouted", [], ["IServiceCollection"], []);
        public CqrsTopologySummary DescribeTopology() => new([_registration], [_route], ["transport"], true);
        public ICqrsConfigurationReport GetReport() => new CqrsConfigurationReport([
            new CqrsConfigurationFinding("CFG000", CqrsConfigurationSeverity.Info, "configuration", "Test configuration is valid."),
        ]);
    }
}
