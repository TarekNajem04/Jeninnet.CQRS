//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//

namespace Jeninnet.CQRS.Cli.Tests;

[TestClass]
public sealed class AdminCommandTests {
    [TestMethod]
    public void Outbox_List_Json_Returns_Seeded_Row() {
        var output = new StringWriter();
        var error = new StringWriter();

        var exit = CliRunner.Run(["outbox", "list", "--assembly", typeof(AdminCommandTests).Assembly.Location, "--json"], output, error);

        MSTestAssertions.That(() => exit.Should().Be(0));
        using var document = JsonDocument.Parse(output.ToString());
        MSTestAssertions.That(() => document.RootElement.GetProperty("schemaVersion").GetInt32().Should().Be(1));
        MSTestAssertions.That(() => document.RootElement.GetProperty("rows").GetArrayLength().Should().Be(1));
        MSTestAssertions.That(() => document.RootElement.GetProperty("rows")[0].GetProperty("key").GetString().Should().Be("out-1"));
    }

    [TestMethod]
    public void Outbox_Purge_Is_Dry_Run_By_Default_And_Requires_Confirm() {
        var dryOutput = new StringWriter();
        var dryError = new StringWriter();
        var dryExit = CliRunner.Run(["outbox", "purge", "--assembly", typeof(AdminCommandTests).Assembly.Location, "--json"], dryOutput, dryError);

        MSTestAssertions.That(() => dryExit.Should().Be(0));
        using(var dry = JsonDocument.Parse(dryOutput.ToString())) {
            MSTestAssertions.That(() => dry.RootElement.GetProperty("result").GetProperty("dryRun").GetBoolean().Should().BeTrue());
            MSTestAssertions.That(() => dry.RootElement.GetProperty("result").GetProperty("removed").GetInt32().Should().Be(0));
        }

        var confirmedOutput = new StringWriter();
        var confirmedError = new StringWriter();
        var confirmedExit = CliRunner.Run(["outbox", "purge", "--confirm", "--assembly", typeof(AdminCommandTests).Assembly.Location, "--json"], confirmedOutput, confirmedError);

        MSTestAssertions.That(() => confirmedExit.Should().Be(0));
        using var confirmed = JsonDocument.Parse(confirmedOutput.ToString());
        MSTestAssertions.That(() => confirmed.RootElement.GetProperty("result").GetProperty("dryRun").GetBoolean().Should().BeFalse());
        MSTestAssertions.That(() => confirmed.RootElement.GetProperty("result").GetProperty("removed").GetInt32().Should().Be(1));
    }

    [TestMethod]
    public void Outbox_List_Tenant_Filter_Is_Forwarded() {
        var output = new StringWriter();
        var error = new StringWriter();

        var exit = CliRunner.Run(["outbox", "list", "--tenant", "acme", "--assembly", typeof(AdminCommandTests).Assembly.Location, "--json"], output, error);

        MSTestAssertions.That(() => exit.Should().Be(0));
        using var document = JsonDocument.Parse(output.ToString());
        MSTestAssertions.That(() => document.RootElement.GetProperty("filter").GetProperty("tenantId").GetString().Should().Be("acme"));
    }

    [TestMethod]
    public void DeadLetter_Replay_Returns_Success() {
        var output = new StringWriter();
        var error = new StringWriter();

        var exit = CliRunner.Run(["dead-letter", "replay", "dead-1", "--assembly", typeof(AdminCommandTests).Assembly.Location, "--json"], output, error);

        MSTestAssertions.That(() => exit.Should().Be(0));
        using var document = JsonDocument.Parse(output.ToString());
        MSTestAssertions.That(() => document.RootElement.GetProperty("result").GetProperty("replayed").GetBoolean().Should().BeTrue());
    }

    [TestMethod]
    public void Deferred_Reschedule_Accepts_Due_Instant() {
        var output = new StringWriter();
        var error = new StringWriter();

        var exit = CliRunner.Run([
            "deferred",
            "reschedule",
            "def-1",
            "--due",
            "2030-01-01T00:00:00Z",
            "--assembly",
            typeof(AdminCommandTests).Assembly.Location,
            "--json",
        ], output, error);

        MSTestAssertions.That(() => exit.Should().Be(0));
        using var document = JsonDocument.Parse(output.ToString());
        MSTestAssertions.That(() => document.RootElement.GetProperty("result").GetProperty("success").GetBoolean().Should().BeTrue());
    }

    [TestMethod]
    public void Saga_Show_Returns_Details() {
        var output = new StringWriter();
        var error = new StringWriter();

        var exit = CliRunner.Run([
            "saga",
            "show",
            "--state-type",
            "OrderSagaState",
            "--id",
            "saga-1",
            "--assembly",
            typeof(AdminCommandTests).Assembly.Location,
            "--json",
        ], output, error);

        MSTestAssertions.That(() => exit.Should().Be(0));
        using var document = JsonDocument.Parse(output.ToString());
        MSTestAssertions.That(() => document.RootElement.GetProperty("details").GetProperty("summary").GetProperty("store").GetString().Should().Be("saga"));
    }

    private static AdminMessageSummary Summary(string key, string store) =>
        new(key, store, "TestMessage", "tenant-1", "pending", DateTimeOffset.UtcNow, 0, null, null, "{}", AdminHeaderRedaction.Redact(null));

    public sealed class TestAdminStoreProvider : ICqrsAdminStoreProvider {
        public IOutboxAdminStore? Outbox => new FakeOutbox();
        public IDeadLetterAdminStore? DeadLetters => new FakeDeadLetters();
        public IDeferredAdminStore? Deferred => new FakeDeferred();
        public ISagaAdminStore? Sagas => new FakeSagas();
    }

    private sealed class FakeOutbox : IOutboxAdminStore {
        private readonly AdminMessageSummary _row = Summary("out-1", "outbox");
        public Task<IReadOnlyList<AdminMessageSummary>> ListAsync(AdminMessageFilter filter, CancellationToken cancellationToken = default) => Task.FromResult<IReadOnlyList<AdminMessageSummary>>([_row]);
        public Task<AdminMessageDetails?> GetAsync(string key, CancellationToken cancellationToken = default) => Task.FromResult<AdminMessageDetails?>(new AdminMessageDetails(_row, "{}"));
        public Task<AdminReplayResult> ReplayAsync(string actor, string key, CancellationToken cancellationToken = default) => Task.FromResult(new AdminReplayResult(key, true, true));
        public Task<AdminPurgeResult> PurgeAsync(string actor, AdminMessageFilter filter, AdminPurgeOptions options, CancellationToken cancellationToken = default) =>
            Task.FromResult(new AdminPurgeResult(1, options.DryRun ? 0 : 1, options.DryRun));
    }

    private sealed class FakeDeadLetters : IDeadLetterAdminStore {
        private readonly AdminMessageSummary _row = Summary("dead-1", "dead-letter");
        public Task<IReadOnlyList<AdminMessageSummary>> ListAsync(AdminMessageFilter filter, CancellationToken cancellationToken = default) => Task.FromResult<IReadOnlyList<AdminMessageSummary>>([_row]);
        public Task<AdminMessageDetails?> GetAsync(string key, CancellationToken cancellationToken = default) => Task.FromResult<AdminMessageDetails?>(new AdminMessageDetails(_row, "{}"));
        public Task<AdminReplayResult> ReplayAsync(string actor, string key, CancellationToken cancellationToken = default) => Task.FromResult(new AdminReplayResult(key, true, true));
        public Task<AdminPurgeResult> PurgeAsync(string actor, AdminMessageFilter filter, AdminPurgeOptions options, CancellationToken cancellationToken = default) =>
            Task.FromResult(new AdminPurgeResult(1, options.DryRun ? 0 : 1, options.DryRun));
    }

    private sealed class FakeDeferred : IDeferredAdminStore {
        private readonly AdminMessageSummary _row = Summary("def-1", "deferred");
        public Task<IReadOnlyList<AdminMessageSummary>> ListAsync(AdminMessageFilter filter, CancellationToken cancellationToken = default) => Task.FromResult<IReadOnlyList<AdminMessageSummary>>([_row]);
        public Task<AdminMessageDetails?> GetAsync(string key, CancellationToken cancellationToken = default) => Task.FromResult<AdminMessageDetails?>(new AdminMessageDetails(_row, "{}"));
        public Task<AdminOperationResult> CancelAsync(string actor, string key, CancellationToken cancellationToken = default) => Task.FromResult(new AdminOperationResult(key, true));
        public Task<AdminOperationResult> RescheduleAsync(string actor, string key, DateTimeOffset dueUtc, CancellationToken cancellationToken = default) => Task.FromResult(new AdminOperationResult(key, true));
    }

    private sealed class FakeSagas : ISagaAdminStore {
        private readonly AdminMessageSummary _row = Summary("saga-1", "saga");
        public Task<IReadOnlyList<AdminMessageSummary>> ListAsync(AdminMessageFilter filter, CancellationToken cancellationToken = default) => Task.FromResult<IReadOnlyList<AdminMessageSummary>>([_row]);
        public Task<AdminMessageDetails?> GetAsync(string stateType, string sagaId, CancellationToken cancellationToken = default) => Task.FromResult<AdminMessageDetails?>(new AdminMessageDetails(_row, "{}"));
        public Task<AdminOperationResult> MarkTerminalAsync(string actor, string stateType, string sagaId, CancellationToken cancellationToken = default) => Task.FromResult(new AdminOperationResult(sagaId, true));
        public Task<SagaActionExecutionResult> ExecuteActionAsync(string actor, string stateType, string sagaId, string action, CancellationToken cancellationToken = default) =>
            Task.FromResult(new SagaActionExecutionResult(sagaId, action, Found: true, Executed: true));
    }
}
