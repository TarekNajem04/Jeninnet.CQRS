//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//
namespace Jeninnet.CQRS.Transport.SqlServer.Tests;

/// <summary>
/// SQL Server adapter tests: the shared transport contract, poison/dead-letter behavior, and
/// redelivery after a restart. The suite uses CQRS_SQLSERVER_CONNECTION and is inconclusive when
/// the variable is absent.
/// </summary>
[TestClass]
public sealed class SqlServerTransportTests : TransportContractTests {
    /// <inheritdoc />
    protected override bool RedeliversFailedHandlers => true;

    /// <inheritdoc />
    protected override bool SupportsCompletionFailureInjection => true;

    /// <inheritdoc />
    protected override bool SupportsLongHandlerLeaseRenewal => true;

    /// <inheritdoc />
    protected override IMessageTransport CreateCompletionFailureTransport(
        IMessageSerializer serializer,
        IMessageTransportHandler[] handlers,
        ITransportFaultInjector faults) {
        RequireProvider();

        var options = CreateOptions(UniquePrefix(), maxDeliveryCount: 3);
        options.VisibilityTimeout = TimeSpan.FromSeconds(1);

        return new SqlServerTransport(
            Options.Create(options),
            serializer,
            handlers,
            new TransportNamingConvention(options.QueuePrefix!),
            CreateDeadLetters(),
            faults: faults);
    }

    /// <inheritdoc />
    protected override IMessageTransport CreateShortLeaseTransport(
        IMessageSerializer serializer,
        IMessageTransportHandler[] handlers) {
        RequireProvider();

        var options = CreateOptions(UniquePrefix(), maxDeliveryCount: 3);
        options.VisibilityTimeout = TimeSpan.FromSeconds(1);

        return new SqlServerTransport(
            Options.Create(options),
            serializer,
            handlers,
            new TransportNamingConvention(options.QueuePrefix!),
            CreateDeadLetters());
    }

    private static string? _connectionString;
    private static string _tableName = string.Empty;
    private static bool _providerAvailable;

    [ClassInitialize]
    public static async Task ClassInitializeAsync(TestContext testContext) {
        _connectionString = Environment.GetEnvironmentVariable("CQRS_SQLSERVER_CONNECTION");
        _tableName = $"CqrsTransportTests_{Guid.NewGuid():N}";

        if(string.IsNullOrWhiteSpace(_connectionString)) {
            return;
        }

        try {
            await using var connection = new SqlConnection(_connectionString);
            await connection.OpenAsync(testContext.CancellationToken).ConfigureAwait(false);
            _providerAvailable = true;
        }
        catch(SqlException) {
            // The suite reports inconclusive per test when the service is unavailable.
        }
    }

    [ClassCleanup]
    public static async Task ClassCleanupAsync() {
        if(!_providerAvailable || string.IsNullOrWhiteSpace(_connectionString)) {
            return;
        }

        try {
            await using var connection = new SqlConnection(_connectionString);
            await connection.OpenAsync().ConfigureAwait(false);
            await using var command = connection.CreateCommand();
            command.CommandText = $"IF OBJECT_ID(N'[dbo].[{_tableName}]', N'U') IS NOT NULL DROP TABLE [dbo].[{_tableName}]";
            await command.ExecuteNonQueryAsync().ConfigureAwait(false);
        }
        catch(SqlException) {
            // Best-effort cleanup; the table name is unique per test class.
        }
    }

    /// <inheritdoc />
    protected override Task<IMessageTransport> CreateTransportAsync(IMessageSerializer serializer, params IMessageTransportHandler[] handlers) {
        RequireProvider();

        var options = CreateOptions(UniquePrefix(), maxDeliveryCount: 3);

        return Task.FromResult<IMessageTransport>(new SqlServerTransport(
            Options.Create(options),
            serializer,
            handlers,
            new TransportNamingConvention(options.QueuePrefix!),
            CreateDeadLetters()));
    }

    [TestMethod]
    public async Task PoisonMessage_IsDeadLetteredAfterTheLimitAsync() {
        RequireProvider();
        var deadLetters = CreateDeadLetters();
        var failed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var options = CreateOptions(UniquePrefix(), maxDeliveryCount: 1);
        var transport = new SqlServerTransport(
            Options.Create(options),
            CreateSerializer(),
            [new FailingHandler(failed)],
            new TransportNamingConvention(options.QueuePrefix!),
            deadLetters);
        await transport.StartAsync(TestContext!.CancellationToken).ConfigureAwait(false);

        try {
            await transport.PublishAsync(new TransportContractMessage("poison", 1), cancellationToken: TestContext.CancellationToken).ConfigureAwait(false);
            await failed.Task.WaitAsync(TimeSpan.FromSeconds(20), TestContext.CancellationToken).ConfigureAwait(false);

            var entries = await WaitForDeadLetterAsync(deadLetters, TestContext.CancellationToken).ConfigureAwait(false);

            MSTestAssertions.That(() => entries.Should().HaveCount(1));
            MSTestAssertions.That(() => entries[0].CommandType.Should().Contain(nameof(TransportContractMessage)));
        }
        finally {
            await transport.StopAsync(CancellationToken.None).ConfigureAwait(false);
        }
    }

    [TestMethod]
    public async Task Restart_RedeliversAFailedMessageAsync() {
        RequireProvider();
        var prefix = UniquePrefix();
        var failed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var options = CreateOptions(prefix, maxDeliveryCount: 5);
        options.VisibilityTimeout = TimeSpan.FromSeconds(2);
        options.RetryDelay = TimeSpan.FromMilliseconds(200);
        var first = new SqlServerTransport(
            Options.Create(options),
            CreateSerializer(),
            [new FailingHandler(failed)],
            new TransportNamingConvention(prefix),
            CreateDeadLetters());
        await first.StartAsync(TestContext!.CancellationToken).ConfigureAwait(false);

        try {
            await first.PublishAsync(new TransportContractMessage("retry", 2), cancellationToken: TestContext.CancellationToken).ConfigureAwait(false);
            await failed.Task.WaitAsync(TimeSpan.FromSeconds(20), TestContext.CancellationToken).ConfigureAwait(false);
        }
        finally {
            await first.StopAsync(CancellationToken.None).ConfigureAwait(false);
        }

        var probe = new TransportProbe();
        var second = new SqlServerTransport(
            Options.Create(options),
            CreateSerializer(),
            [probe],
            new TransportNamingConvention(prefix),
            CreateDeadLetters());
        await second.StartAsync(TestContext.CancellationToken).ConfigureAwait(false);

        try {
            await SpinUntilAsync(() => probe.Received.Count >= 1, "redelivery after restart", TestContext.CancellationToken).ConfigureAwait(false);
            var body = (TransportContractMessage?)CreateSerializer().Deserialize(probe.Received[0].Payload.Span, typeof(TransportContractMessage));

            MSTestAssertions.That(() => body.Should().Be(new TransportContractMessage("retry", 2)));
        }
        finally {
            await second.StopAsync(CancellationToken.None).ConfigureAwait(false);
        }
    }

    private static SqlServerTransportOptions CreateOptions(string prefix, int maxDeliveryCount) =>
        new() {
            ConnectionString = _connectionString!,
            TableName = _tableName,
            QueuePrefix = prefix,
            EnsureSchema = true,
            PollInterval = TimeSpan.FromMilliseconds(50),
            VisibilityTimeout = TimeSpan.FromSeconds(2),
            RetryDelay = TimeSpan.FromMilliseconds(200),
            MaxDeliveryCount = maxDeliveryCount,
            BatchSize = 1,
            CommandTimeoutSeconds = 30,
        };

    private static JsonMessageSerializer CreateSerializer() =>
        new(Options.Create(new JsonMessageSerializerOptions()));

    private static InMemoryDeadLetterStore CreateDeadLetters() =>
        new(Options.Create(new DeadLetterOptions()));

    private static string UniquePrefix() =>
        $"sqltest-{Guid.NewGuid():N}";

    private static async Task<IReadOnlyList<DeadLetterEntry>> WaitForDeadLetterAsync(InMemoryDeadLetterStore store, CancellationToken cancellationToken) {
        var deadline = Environment.TickCount64 + 20_000;

        while(Environment.TickCount64 < deadline) {
            var entries = await store.ListAsync(cancellationToken).ConfigureAwait(false);

            if(entries.Count > 0) {
                return entries;
            }

            await Task.Delay(50, cancellationToken).ConfigureAwait(false);
        }

        return await store.ListAsync(cancellationToken).ConfigureAwait(false);
    }

    private static async Task SpinUntilAsync(Func<bool> condition, string what, CancellationToken cancellationToken) {
        var deadline = Environment.TickCount64 + 20_000;

        while(!condition() && Environment.TickCount64 < deadline) {
            await Task.Delay(50, cancellationToken).ConfigureAwait(false);
        }

        MSTestAssertions.That(() => condition().Should().BeTrue($"timed out waiting for: {what}"));
    }

    private static void RequireProvider() {
        if(!_providerAvailable) {
            MSTestAssertions.That(() => throw new AssertInconclusiveException("SQL Server is not available; set CQRS_SQLSERVER_CONNECTION and start the service."));
        }
    }

    private sealed class FailingHandler(TaskCompletionSource firstFailure) : IMessageTransportHandler {
        public Task HandleAsync(TransportEnvelope envelope, CancellationToken cancellationToken = default) {
            firstFailure.TrySetResult();

            throw new InvalidOperationException("benchmark failure");
        }
    }
}
