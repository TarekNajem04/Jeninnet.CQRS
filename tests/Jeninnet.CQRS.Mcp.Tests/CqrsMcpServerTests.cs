//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//

namespace Jeninnet.CQRS.Mcp.Tests;

[TestClass]
public sealed class CqrsMcpServerTests {
    [TestMethod]
    public async Task Server_ListsReadOnlyToolsResourcesAndCatalogAsync() {
        await using var provider = CreateProvider(includeStores: true, includeSchema: true);
        await using var session = await McpTestSession.CreateAsync(provider);

        var tools = await session.Client.ListToolsAsync();
        var toolNames = tools.Select(static tool => tool.Name).ToArray();

        MSTestAssertions.That(() => toolNames.Should().Contain("cqrs_handler_catalog"));
        MSTestAssertions.That(() => toolNames.Should().Contain("cqrs_route_explanation"));
        MSTestAssertions.That(() => toolNames.Should().Contain("cqrs_outbox_health"));
        MSTestAssertions.That(() => toolNames.Should().Contain("cqrs_dead_letter_health"));
        MSTestAssertions.That(() => toolNames.Should().Contain("cqrs_saga_health"));
        MSTestAssertions.That(() => toolNames.Should().Contain("cqrs_schema_summary"));
        MSTestAssertions.That(() => toolNames.Should().Contain("cqrs_documentation_links"));

        var resources = await session.Client.ListResourcesAsync();
        var resourceUris = resources.Select(static resource => resource.Uri).ToArray();

        MSTestAssertions.That(() => resourceUris.Should().Contain("cqrs://operations/catalog"));
        MSTestAssertions.That(() => resourceUris.Should().Contain("cqrs://operations/health"));
        MSTestAssertions.That(() => resourceUris.Should().Contain("cqrs://operations/schemas"));
        MSTestAssertions.That(() => resourceUris.Should().Contain("cqrs://docs/links"));

        var catalog = await CallAsync(session.Client, "cqrs_handler_catalog", new Dictionary<string, object?>());
        MSTestAssertions.That(() => catalog.Should().Contain("OrderPlaced"));
        MSTestAssertions.That(() => catalog.Should().Contain("OrderHandler"));

        var catalogResource = await session.Client.ReadResourceAsync("cqrs://operations/catalog");
        var catalogText = string.Join("\n", catalogResource.Contents
            .OfType<TextResourceContents>()
            .Select(static content => content.Text));
        MSTestAssertions.That(() => catalogText.Should().Contain("OrderPlaced"));

        var route = await CallAsync(
            session.Client,
            "cqrs_route_explanation",
            new Dictionary<string, object?> { ["messageType"] = "OrderPlaced" });
        MSTestAssertions.That(() => route.Should().Contain("\"found\":true"));
        MSTestAssertions.That(() => route.Should().Contain("local route"));

        var outbox = await CallAsync(
            session.Client,
            "cqrs_outbox_health",
            new Dictionary<string, object?> { ["limit"] = 5 });
        MSTestAssertions.That(() => outbox.Should().Contain("\"available\":true"));
        MSTestAssertions.That(() => outbox.Should().Contain("outbox-1"));
        AssertNoSensitiveData(outbox);

        var schema = await CallAsync(
            session.Client,
            "cqrs_schema_summary",
            new Dictionary<string, object?> { ["messageType"] = "OrderPlaced" });
        MSTestAssertions.That(() => schema.Should().Contain("\"found\":true"));
        MSTestAssertions.That(() => schema.Should().Contain("orderId"));
    }

    [TestMethod]
    public async Task Server_FailsClosedWhenAdminStoresAreAbsentAsync() {
        await using var provider = CreateProvider(includeStores: false, includeSchema: false);
        await using var session = await McpTestSession.CreateAsync(provider);

        var outbox = await CallAsync(session.Client, "cqrs_outbox_health", new Dictionary<string, object?>());

        MSTestAssertions.That(() => outbox.Should().Contain("\"available\":false"));
        MSTestAssertions.That(() => outbox.Should().Contain("\"count\":0"));
    }

    [TestMethod]
    public async Task Server_CapsRowsWhenStoreIgnoresLimitAsync() {
        await using var provider = CreateProvider(includeStores: true, includeSchema: true);
        await using var session = await McpTestSession.CreateAsync(provider);

        var outbox = await CallAsync(
            session.Client,
            "cqrs_outbox_health",
            new Dictionary<string, object?> { ["limit"] = 2 });

        MSTestAssertions.That(() => outbox.Should().Contain("outbox-2"));
        MSTestAssertions.That(() => outbox.Contains("outbox-3").Should().BeFalse());
        MSTestAssertions.That(() => outbox.Should().Contain("\"truncated\":true"));
    }

    [TestMethod]
    public async Task Server_OmitsPayloadsHeadersTenantIdsAndErrorsAsync() {
        await using var provider = CreateProvider(includeStores: true, includeSchema: true);
        await using var session = await McpTestSession.CreateAsync(provider);

        var outbox = await CallAsync(session.Client, "cqrs_outbox_health", new Dictionary<string, object?>());
        var deadLetters = await CallAsync(session.Client, "cqrs_dead_letter_health", new Dictionary<string, object?>());
        var sagas = await CallAsync(session.Client, "cqrs_saga_health", new Dictionary<string, object?>());

        AssertNoSensitiveData(outbox);
        AssertNoSensitiveData(deadLetters);
        AssertNoSensitiveData(sagas);
    }

    private static ServiceProvider CreateProvider(bool includeStores, bool includeSchema) {
        var services = new ServiceCollection();
        services.AddCqrsMcpServer(options => {
            options.MaxCatalogItems = 10;
            options.MaxStoreRows = 5;
        });
        services.AddSingleton<ICqrsApplicationDiagnostics, FakeApplicationDiagnostics>();

        if(includeStores) {
            services.AddSingleton<IOutboxAdminStore, FakeOutboxAdminStore>();
            services.AddSingleton<IDeadLetterAdminStore, FakeDeadLetterAdminStore>();
            services.AddSingleton<ISagaAdminStore, FakeSagaAdminStore>();
        }

        if(includeSchema) {
            services.AddSingleton<ICqrsMcpSchemaSource, FakeSchemaSource>();
        }

        return services.BuildServiceProvider();
    }

    private static async Task<string> CallAsync(
        McpClient client,
        string toolName,
        IReadOnlyDictionary<string, object?> arguments) {
        var tools = await client.ListToolsAsync();
        var tool = tools.Single(candidate => candidate.Name == toolName);
        var result = await tool.CallAsync(arguments, progress: null, options: null);

        MSTestAssertions.That(() => (result.IsError ?? false).Should().BeFalse());
        return string.Join("\n", result.Content.OfType<TextContentBlock>().Select(static block => block.Text));
    }

    private static void AssertNoSensitiveData(string text) {
        MSTestAssertions.That(() => text.Contains("payload-preview-secret").Should().BeFalse());
        MSTestAssertions.That(() => text.Contains("Bearer secret").Should().BeFalse());
        MSTestAssertions.That(() => text.Contains("tenant-secret").Should().BeFalse());
        MSTestAssertions.That(() => text.Contains("connection string secret").Should().BeFalse());
    }

    private sealed class FakeApplicationDiagnostics : ICqrsApplicationDiagnostics {
        public CqrsApplicationDescription Describe() =>
            new(
                "Test",
                [new CqrsDiagnosticHandler("OrderHandler", "OrderPlaced", null, "command")],
                [new CqrsDiagnosticRoute("OrderPlaced", "local", ["OrderHandler"], "local route")],
                [],
                []);
    }

    private sealed class FakeSchemaSource : ICqrsMcpSchemaSource {
        public ValueTask<MessageSchemaManifest?> GetManifestAsync(CancellationToken cancellationToken = default) =>
            ValueTask.FromResult<MessageSchemaManifest?>(
                new MessageSchemaManifest(
                    MessageSchemaManifest.CurrentSchemaVersion,
                    [
                        new MessageSchema(
                            "Tests.OrderPlaced",
                            "OrderPlaced",
                            1,
                            "application/json",
                            [new MessageSchemaProperty("orderId", "string", true, false, "uuid")])
                    ]));
    }

    private sealed class FakeOutboxAdminStore : IOutboxAdminStore {
        public Task<IReadOnlyList<AdminMessageSummary>> ListAsync(AdminMessageFilter filter, CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<AdminMessageSummary>>(
                Enumerable.Range(1, 10).Select(static index => SensitiveSummary($"outbox-{index}")).ToArray());

        public Task<AdminMessageDetails?> GetAsync(string key, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<AdminReplayResult> ReplayAsync(string actor, string key, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<AdminPurgeResult> PurgeAsync(string actor, AdminMessageFilter filter, AdminPurgeOptions options, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();
    }

    private sealed class FakeDeadLetterAdminStore : IDeadLetterAdminStore {
        public Task<IReadOnlyList<AdminMessageSummary>> ListAsync(AdminMessageFilter filter, CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<AdminMessageSummary>>([SensitiveSummary("dead-1")]);

        public Task<AdminMessageDetails?> GetAsync(string key, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<AdminReplayResult> ReplayAsync(string actor, string key, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<AdminPurgeResult> PurgeAsync(string actor, AdminMessageFilter filter, AdminPurgeOptions options, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();
    }

    private sealed class FakeSagaAdminStore : ISagaAdminStore {
        public Task<IReadOnlyList<AdminMessageSummary>> ListAsync(AdminMessageFilter filter, CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<AdminMessageSummary>>([SensitiveSummary("saga-1")]);

        public Task<AdminMessageDetails?> GetAsync(string stateType, string sagaId, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<AdminOperationResult> MarkTerminalAsync(string actor, string stateType, string sagaId, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<SagaActionExecutionResult> ExecuteActionAsync(string actor, string stateType, string sagaId, string action, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();
    }

    private static AdminMessageSummary SensitiveSummary(string key) =>
        new(
            key,
            "test",
            "OrderPlaced",
            "tenant-secret",
            "pending",
            DateTimeOffset.UnixEpoch,
            Attempts: 2,
            ErrorType: "System.TimeoutException",
            ErrorMessage: "connection string secret",
            PayloadPreview: "payload-preview-secret",
            Headers: new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) {
                ["Authorization"] = "Bearer secret"
            });
}

internal sealed class McpTestSession : IAsyncDisposable {
    private readonly AsyncServiceScope _scope;
    private readonly McpServer _server;

    private McpTestSession(AsyncServiceScope scope, McpServer server, McpClient client) {
        _scope = scope;
        _server = server;
        Client = client;
    }

    internal McpClient Client { get; }

    internal static async Task<McpTestSession> CreateAsync(IServiceProvider provider) {
        var scope = provider.CreateAsyncScope();
        var clientToServer = new Pipe();
        var serverToClient = new Pipe();

        var toolCollection = new McpServerPrimitiveCollection<McpServerTool>();
        foreach(var method in typeof(CqrsMcpTools)
            .GetMethods(BindingFlags.Public | BindingFlags.Static)
            .Where(static method => method.GetCustomAttribute<McpServerToolAttribute>() is not null)) {
            toolCollection.Add(McpServerTool.Create(
                method,
                target: null,
                new McpServerToolCreateOptions { Services = scope.ServiceProvider }));
        }

        var resourceCollection = new McpServerResourceCollection();
        foreach(var method in typeof(CqrsMcpResources)
            .GetMethods(BindingFlags.Public | BindingFlags.Static)
            .Where(static method => method.GetCustomAttribute<McpServerResourceAttribute>() is not null)) {
            resourceCollection.Add(McpServerResource.Create(
                method,
                target: null,
                new McpServerResourceCreateOptions { Services = scope.ServiceProvider }));
        }

        var server = McpServer.Create(
            new StreamServerTransport(clientToServer.Reader.AsStream(), serverToClient.Writer.AsStream(), "test"),
            new McpServerOptions {
                ToolCollection = toolCollection,
                ResourceCollection = resourceCollection,
                ScopeRequests = false
            },
            loggerFactory: null,
            serviceProvider: scope.ServiceProvider);

        _ = server.RunAsync();
        await Task.Yield();

        var client = await McpClient.CreateAsync(
            new StreamClientTransport(clientToServer.Writer.AsStream(), serverToClient.Reader.AsStream(), loggerFactory: null),
            loggerFactory: null);

        return new McpTestSession(scope, server, client);
    }

    public async ValueTask DisposeAsync() {
        await Client.DisposeAsync().ConfigureAwait(false);
        await _server.DisposeAsync().ConfigureAwait(false);
        await _scope.DisposeAsync().ConfigureAwait(false);
    }
}
