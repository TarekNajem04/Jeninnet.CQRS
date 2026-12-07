//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//

using System.Security.Claims;
using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.Options;

namespace Jeninnet.CQRS.AspNetCore.Tests;

/// <summary>
/// End-to-end tests for the read-only administration dashboard: loopback defaults, filters,
/// redaction, payload opt-in, explicit replay, and unregistered stores.
/// </summary>
[TestClass]
public class CqrsAdminDashboardTests {
    public TestContext? TestContext { get; set; }

    [TestMethod]
    public async Task Snapshot_ListsAllStores_AndPassesFiltersAsync() {
        // Arrange
        await using var app = await StartAppAsync();
        using var client = app.GetTestClient();
        var stores = app.Services.GetRequiredService<AdminStores>();

        // Act
        var response = await client.GetAsync(
            "/_cqrs/admin/api/snapshot?tenant=acme&type=ReserveStock&status=failed&correlation=corr-1&newer-than=2026-01-01T00:00:00Z&older-than=2026-12-31T00:00:00Z&limit=25&offset=5",
            TestContext!.CancellationToken);
        var body = await response.Content.ReadAsStringAsync(TestContext.CancellationToken);
        using var document = JsonDocument.Parse(body);
        var root = document.RootElement;

        // Assert
        MSTestAssertions.That(() => response.StatusCode.Should().Be(HttpStatusCode.OK));
        MSTestAssertions.That(() => root.GetProperty("outbox").GetArrayLength().Should().Be(1));
        MSTestAssertions.That(() => root.GetProperty("deadLetters").GetArrayLength().Should().Be(1));
        MSTestAssertions.That(() => root.GetProperty("deferred").GetArrayLength().Should().Be(1));
        MSTestAssertions.That(() => root.GetProperty("inbox").GetArrayLength().Should().Be(1));
        MSTestAssertions.That(() => root.GetProperty("scheduler").GetArrayLength().Should().Be(1));
        MSTestAssertions.That(() => root.GetProperty("jobs").GetArrayLength().Should().Be(1));
        MSTestAssertions.That(() => root.GetProperty("sagas").GetArrayLength().Should().Be(1));
        MSTestAssertions.That(() => root.GetProperty("stores").GetArrayLength().Should().Be(7));
        MSTestAssertions.That(() => root.GetProperty("stores").EnumerateArray().All(store => store.GetProperty("registered").GetBoolean()).Should().BeTrue());

        var filters = root.GetProperty("filters");
        MSTestAssertions.That(() => filters.GetProperty("tenantId").GetString().Should().Be("acme"));
        MSTestAssertions.That(() => filters.GetProperty("messageType").GetString().Should().Be("ReserveStock"));
        MSTestAssertions.That(() => filters.GetProperty("status").GetString().Should().Be("failed"));
        MSTestAssertions.That(() => filters.GetProperty("correlationId").GetString().Should().Be("corr-1"));
        MSTestAssertions.That(() => filters.GetProperty("limit").GetInt32().Should().Be(25));
        MSTestAssertions.That(() => filters.GetProperty("offset").GetInt32().Should().Be(5));

        var filter = stores.Outbox.LastFilter!;
        MSTestAssertions.That(() => filter.TenantId.Should().Be("acme"));
        MSTestAssertions.That(() => filter.MessageType.Should().Be("ReserveStock"));
        MSTestAssertions.That(() => filter.Status.Should().Be("failed"));
        MSTestAssertions.That(() => filter.CorrelationId.Should().Be("corr-1"));
        MSTestAssertions.That(() => filter.NewerThanUtc.GetValueOrDefault().Should().Be(new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero)));
        MSTestAssertions.That(() => filter.OlderThanUtc.GetValueOrDefault().Should().Be(new DateTimeOffset(2026, 12, 31, 0, 0, 0, TimeSpan.Zero)));
        MSTestAssertions.That(() => filter.Limit.Should().Be(25));
        MSTestAssertions.That(() => filter.Offset.Should().Be(5));
        MSTestAssertions.That(() => stores.DeadLetters.LastFilter.Should().NotBeNull());
        MSTestAssertions.That(() => stores.Deferred.LastFilter.Should().NotBeNull());
        MSTestAssertions.That(() => stores.Inbox.LastFilter.Should().NotBeNull());
        MSTestAssertions.That(() => stores.Scheduler.LastFilter.Should().NotBeNull());
        MSTestAssertions.That(() => stores.Jobs.LastFilter.Should().NotBeNull());
        MSTestAssertions.That(() => stores.Sagas.LastFilter.Should().NotBeNull());
    }

    [TestMethod]
    public async Task Snapshot_ClampsLimitAndOffsetAsync() {
        // Arrange
        await using var app = await StartAppAsync();
        using var client = app.GetTestClient();
        var stores = app.Services.GetRequiredService<AdminStores>();

        // Act
        var response = await client.GetAsync(
            "/_cqrs/admin/api/snapshot?limit=10000&offset=-5",
            TestContext!.CancellationToken);

        // Assert
        MSTestAssertions.That(() => response.StatusCode.Should().Be(HttpStatusCode.OK));
        MSTestAssertions.That(() => stores.Outbox.LastFilter!.Limit.Should().Be(200));
        MSTestAssertions.That(() => stores.Outbox.LastFilter!.Offset.Should().Be(0));
    }

    [TestMethod]
    public async Task Snapshot_RejectsMalformedFilterAsync() {
        // Arrange
        await using var app = await StartAppAsync();
        using var client = app.GetTestClient();

        // Act
        var response = await client.GetAsync(
            "/_cqrs/admin/api/snapshot?newer-than=not-a-date",
            TestContext!.CancellationToken);

        // Assert
        MSTestAssertions.That(() => response.StatusCode.Should().Be(HttpStatusCode.BadRequest));
        MSTestAssertions.That(() => response.Content.Headers.ContentType?.MediaType.Should().Be("application/problem+json"));
    }

    [TestMethod]
    public async Task Detail_RedactsHeaders_AndHidesPayloadByDefaultAsync() {
        // Arrange
        await using var app = await StartAppAsync();
        using var client = app.GetTestClient();

        // Act
        var response = await client.GetAsync("/_cqrs/admin/api/dead-letters/dl-1", TestContext!.CancellationToken);
        var body = await response.Content.ReadAsStringAsync(TestContext.CancellationToken);
        using var document = JsonDocument.Parse(body);
        var root = document.RootElement;

        // Assert
        MSTestAssertions.That(() => response.StatusCode.Should().Be(HttpStatusCode.OK));
        MSTestAssertions.That(() => (root.GetProperty("payload").ValueKind == JsonValueKind.Null).Should().BeTrue());
        var headers = root.GetProperty("headers");
        MSTestAssertions.That(() => headers.GetProperty("Authorization").GetString().Should().Be("***"));
        MSTestAssertions.That(() => headers.GetProperty("traceparent").GetString().Should().Be("00-abc-def-01"));
        MSTestAssertions.That(() => root.GetProperty("summary").TryGetProperty("payloadPreview", out _).Should().BeFalse());
    }

    [TestMethod]
    public async Task Detail_ReturnsPayloadOnlyWhenExplicitlyEnabledAsync() {
        // Arrange
        await using var app = await StartAppAsync(options => options.AllowPayloadInspection = true);
        using var client = app.GetTestClient();

        // Act
        var hidden = await client.GetAsync("/_cqrs/admin/api/dead-letters/dl-1", TestContext!.CancellationToken);
        var shown = await client.GetAsync("/_cqrs/admin/api/dead-letters/dl-1?includePayload=true", TestContext!.CancellationToken);
        using var hiddenDocument = JsonDocument.Parse(await hidden.Content.ReadAsStringAsync(TestContext.CancellationToken));
        using var shownDocument = JsonDocument.Parse(await shown.Content.ReadAsStringAsync(TestContext.CancellationToken));

        // Assert
        MSTestAssertions.That(() => (hiddenDocument.RootElement.GetProperty("payload").ValueKind == JsonValueKind.Null).Should().BeTrue());
        MSTestAssertions.That(() => shownDocument.RootElement.GetProperty("payload").GetString().Should().Be("{\"orderId\":1}"));
    }

    [TestMethod]
    public async Task Detail_NewStores_ReturnSummariesAndGatePayloadsAsync() {
        // Arrange
        await using var app = await StartAppAsync(configure: options => options.AllowPayloadInspection = true);
        using var client = app.GetTestClient();

        // Act
        var inbox = await client.GetAsync("/_cqrs/admin/api/inbox/inbox-1?tenant=acme", TestContext!.CancellationToken);
        var scheduler = await client.GetAsync("/_cqrs/admin/api/scheduler/sched-1?tenant=acme&includePayload=true", TestContext.CancellationToken);
        var jobs = await client.GetAsync("/_cqrs/admin/api/jobs/job-1?includePayload=true", TestContext.CancellationToken);
        var inboxBody = await inbox.Content.ReadAsStringAsync(TestContext.CancellationToken);
        var schedulerBody = await scheduler.Content.ReadAsStringAsync(TestContext.CancellationToken);
        var jobsBody = await jobs.Content.ReadAsStringAsync(TestContext.CancellationToken);

        // Assert
        MSTestAssertions.That(() => inbox.StatusCode.Should().Be(HttpStatusCode.OK));
        MSTestAssertions.That(() => scheduler.StatusCode.Should().Be(HttpStatusCode.OK));
        MSTestAssertions.That(() => jobs.StatusCode.Should().Be(HttpStatusCode.OK));
        MSTestAssertions.That(() => inboxBody.Should().Contain("\"store\":\"inbox\""));
        MSTestAssertions.That(() => schedulerBody.Should().Contain("\"store\":\"scheduler\""));
        MSTestAssertions.That(() => jobsBody.Should().Contain("\"store\":\"jobs\""));
        MSTestAssertions.That(() => schedulerBody.Should().Contain("scheduled payload"));
        MSTestAssertions.That(() => jobsBody.Should().Contain("job payload"));
    }

    [TestMethod]
    public async Task Replay_IsDisabledByDefaultAsync() {
        // Arrange
        await using var app = await StartAppAsync();
        using var client = app.GetTestClient();
        var stores = app.Services.GetRequiredService<AdminStores>();

        // Act
        var response = await client.PostAsync(
            "/_cqrs/admin/api/dead-letters/replay?key=dl-1",
            content: null,
            TestContext!.CancellationToken);

        // Assert
        MSTestAssertions.That(() => response.StatusCode.Should().Be(HttpStatusCode.Forbidden));
        MSTestAssertions.That(() => stores.DeadLetters.LastReplay.Should().BeNull());
    }

    [TestMethod]
    public async Task Replay_RequiresExplicitEnablementAsync() {
        // Arrange
        await using var app = await StartAppAsync(options => options.EnableDeadLetterReplay = true);
        using var client = app.GetTestClient();
        var stores = app.Services.GetRequiredService<AdminStores>();

        // Act
        var response = await client.PostAsync(
            "/_cqrs/admin/api/dead-letters/replay?key=dl-1",
            content: null,
            TestContext!.CancellationToken);

        // Assert
        MSTestAssertions.That(() => response.StatusCode.Should().Be(HttpStatusCode.OK));
        var (actor, key) = stores.DeadLetters.LastReplay.GetValueOrDefault();
        MSTestAssertions.That(() => actor.Should().Be("cqrs-admin-api"));
        MSTestAssertions.That(() => key.Should().Be("dl-1"));
    }

    [TestMethod]
    public async Task Replay_WithAuthenticatedOperator_UsesIdentityAsActorAsync() {
        // Arrange
        await using var app = await StartAppAsync(
            options => options.EnableDeadLetterReplay = true,
            configureServices: AddTestAuthentication,
            enableAuthorization: true);
        using var client = app.GetTestClient();
        var stores = app.Services.GetRequiredService<AdminStores>();
        using var request = new HttpRequestMessage(HttpMethod.Post, "/_cqrs/admin/api/dead-letters/replay?key=dl-1");
        request.Headers.Add(TestAuthHandler.UserHeader, "operator");

        // Act
        var response = await client.SendAsync(request, TestContext!.CancellationToken);

        // Assert
        MSTestAssertions.That(() => response.StatusCode.Should().Be(HttpStatusCode.OK));
        var (actor, key) = stores.DeadLetters.LastReplay.GetValueOrDefault();
        MSTestAssertions.That(() => actor.Should().Be("operator"));
        MSTestAssertions.That(() => key.Should().Be("dl-1"));
    }

    [TestMethod]
    public async Task RemoteCaller_WithAllowRemoteButNoAuthorization_FailsAtMappingAsync() {
        // Arrange
        InvalidOperationException? thrown = null;

        // Act
        try {
            await using var app = await StartAppAsync(options => options.AllowRemote = true, remote: true);
        }
        catch(InvalidOperationException exception) {
            thrown = exception;
        }

        // Assert
        MSTestAssertions.That(() => thrown.Should().NotBeNull());
        MSTestAssertions.That(() => thrown!.Message.Should().Contain("AuthorizationPolicy"));
    }

    [TestMethod]
    public async Task RemoteCaller_WithPolicy_RequiresAuthenticationBeforeStoreAccessAsync() {
        // Arrange
        await using var app = await StartAppAsync(
            options => {
                options.AllowRemote = true;
                options.AuthorizationPolicy = "operations";
            },
            remote: true,
            configureServices: AddTestAuthentication,
            enableAuthorization: true);
        using var client = app.GetTestClient();
        var stores = app.Services.GetRequiredService<AdminStores>();

        // Act
        var anonymous = await client.GetAsync("/_cqrs/admin/api/snapshot", TestContext!.CancellationToken);
        var filterAfterAnonymous = stores.Outbox.LastFilter;
        using var authenticatedRequest = new HttpRequestMessage(HttpMethod.Get, "/_cqrs/admin/api/snapshot");
        authenticatedRequest.Headers.Add(TestAuthHandler.UserHeader, "operator");
        var authenticated = await client.SendAsync(authenticatedRequest, TestContext.CancellationToken);

        // Assert
        MSTestAssertions.That(() => anonymous.StatusCode.Should().Be(HttpStatusCode.Unauthorized));
        MSTestAssertions.That(() => filterAfterAnonymous.Should().BeNull());
        MSTestAssertions.That(() => authenticated.StatusCode.Should().Be(HttpStatusCode.OK));
    }

    [TestMethod]
    public async Task RemoteCaller_WithRoles_RejectsMissingRoleAsync() {
        // Arrange
        await using var app = await StartAppAsync(
            options => {
                options.AllowRemote = true;
                options.RequiredRoles = ["operations"];
            },
            remote: true,
            configureServices: services => {
                AddTestAuthentication(services);
                services.AddAuthorization();
            },
            enableAuthorization: true);
        using var client = app.GetTestClient();

        // Act
        using var noRoleRequest = new HttpRequestMessage(HttpMethod.Get, "/_cqrs/admin/api/snapshot");
        noRoleRequest.Headers.Add(TestAuthHandler.UserHeader, "operator");
        var noRole = await client.SendAsync(noRoleRequest, TestContext!.CancellationToken);

        using var roleRequest = new HttpRequestMessage(HttpMethod.Get, "/_cqrs/admin/api/snapshot");
        roleRequest.Headers.Add(TestAuthHandler.UserHeader, "operator");
        roleRequest.Headers.Add(TestAuthHandler.RoleHeader, "operations");
        var withRole = await client.SendAsync(roleRequest, TestContext.CancellationToken);

        // Assert
        MSTestAssertions.That(() => noRole.StatusCode.Should().Be(HttpStatusCode.Forbidden));
        MSTestAssertions.That(() => withRole.StatusCode.Should().Be(HttpStatusCode.OK));
    }

    [TestMethod]
    public async Task Replay_WithAntiforgeryRequired_RejectsMissingTokenAsync() {
        // Arrange
        await using var app = await StartAppAsync(
            options => {
                options.EnableDeadLetterReplay = true;
                options.RequireAntiforgeryToken = true;
            },
            configureServices: services => services.AddAntiforgery());
        using var client = app.GetTestClient();
        var stores = app.Services.GetRequiredService<AdminStores>();

        // Act
        var response = await client.PostAsync(
            "/_cqrs/admin/api/dead-letters/replay?key=dl-1",
            content: null,
            TestContext!.CancellationToken);

        // Assert
        MSTestAssertions.That(() => response.StatusCode.Should().Be(HttpStatusCode.BadRequest));
        MSTestAssertions.That(() => stores.DeadLetters.LastReplay.Should().BeNull());
    }

    [TestMethod]
    public async Task RemoteCaller_IsRejectedUnlessExplicitlyAllowedAsync() {
        // Arrange
        await using var blocked = await StartAppAsync(remote: true);
        using var blockedClient = blocked.GetTestClient();
        await using var allowed = await StartAppAsync(
            options => {
                options.AllowRemote = true;
                options.AuthorizationPolicy = "operations";
            },
            remote: true,
            configureServices: AddTestAuthentication,
            enableAuthorization: true);
        using var allowedClient = allowed.GetTestClient();
        using var allowedRequest = new HttpRequestMessage(HttpMethod.Get, "/_cqrs/admin/api/snapshot");
        allowedRequest.Headers.Add(TestAuthHandler.UserHeader, "operator");

        // Act
        var blockedResponse = await blockedClient.GetAsync("/_cqrs/admin/api/snapshot", TestContext!.CancellationToken);
        var allowedResponse = await allowedClient.SendAsync(allowedRequest, TestContext!.CancellationToken);

        // Assert
        MSTestAssertions.That(() => blockedResponse.StatusCode.Should().Be(HttpStatusCode.Forbidden));
        MSTestAssertions.That(() => allowedResponse.StatusCode.Should().Be(HttpStatusCode.OK));
    }

    [TestMethod]
    public async Task Dashboard_ServesHtmlWithSecurityHeadersAsync() {
        // Arrange
        await using var app = await StartAppAsync();
        using var client = app.GetTestClient();

        // Act
        var response = await client.GetAsync("/_cqrs/admin", TestContext!.CancellationToken);
        var body = await response.Content.ReadAsStringAsync(TestContext.CancellationToken);
        var trailingSlash = await client.GetAsync("/_cqrs/admin/", TestContext!.CancellationToken);

        // Assert
        MSTestAssertions.That(() => response.StatusCode.Should().Be(HttpStatusCode.OK));
        MSTestAssertions.That(() => trailingSlash.StatusCode.Should().Be(HttpStatusCode.OK));
        MSTestAssertions.That(() => response.Content.Headers.ContentType?.MediaType.Should().Be("text/html"));
        MSTestAssertions.That(() => body.Should().Contain("Jeninnet CQRS Admin"));
        MSTestAssertions.That(() => body.Should().Contain("Store status"));
        MSTestAssertions.That(() => body.Should().Contain("Inbox"));
        MSTestAssertions.That(() => body.Should().Contain("Scheduler"));
        MSTestAssertions.That(() => body.Should().Contain("Jobs"));
        MSTestAssertions.That(() => body.Should().Contain("Dead letters"));
        MSTestAssertions.That(() => body.Should().Contain("Stuck only"));
        MSTestAssertions.That(() => body.Should().Contain("Timeline"));
        MSTestAssertions.That(() => response.Headers.Contains("Content-Security-Policy").Should().BeTrue());
        MSTestAssertions.That(() => response.Headers.Contains("Cache-Control").Should().BeTrue());
    }

    [TestMethod]
    public async Task SagaTimeline_ReturnsOrderedEntriesAndDeadLetterLinksAsync() {
        // Arrange
        await using var app = await StartAppAsync();
        using var client = app.GetTestClient();
        var stores = app.Services.GetRequiredService<AdminStores>();
        var baseTime = new DateTimeOffset(2026, 12, 5, 10, 0, 0, TimeSpan.Zero);
        stores.Timeline.Entries.AddRange([
            new SagaTimelineEntry("saga-1", "Fake.ReserveStock", baseTime, SagaTimelineKind.Transition,
                ToState: "AwaitingPayment", MessageType: "OrderPlaced", Status: "Created", Version: 1),
            new SagaTimelineEntry("saga-1", "Fake.ReserveStock", baseTime.AddMinutes(1), SagaTimelineKind.Compensation,
                FromState: "AwaitingPayment", ToState: "Faulted", MessageType: "PaymentFailed", Version: 2, StepId: "step-2"),
            new SagaTimelineEntry("saga-1", "Fake.ReserveStock", baseTime.AddMinutes(2), SagaTimelineKind.Transition,
                FromState: "AwaitingPayment", ToState: "Faulted", MessageType: "PaymentFailed", Status: "Transitioned", Version: 3),
            new SagaTimelineEntry("saga-1", "Fake.ReserveStock", baseTime.AddMinutes(3), SagaTimelineKind.Transition,
                FromState: "Waiting", ToState: "TimedOut", MessageType: "TimeoutElapsed", Status: "Transitioned", Version: 4, IsTimeout: true),
        ]);

        // Act
        var response = await client.GetAsync("/_cqrs/admin/api/sagas/timeline/ReserveStock/saga-1", TestContext!.CancellationToken);
        var body = await response.Content.ReadAsStringAsync(TestContext.CancellationToken);
        using var document = JsonDocument.Parse(body);
        var root = document.RootElement;

        // Assert
        MSTestAssertions.That(() => response.StatusCode.Should().Be(HttpStatusCode.OK));
        MSTestAssertions.That(() => root.GetProperty("saga").GetProperty("key").GetString().Should().Be("saga-1"));
        var entries = root.GetProperty("entries");
        MSTestAssertions.That(() => entries.GetArrayLength().Should().Be(4));
        MSTestAssertions.That(() => entries[1].GetProperty("kind").GetString().Should().Be("Compensation"));
        MSTestAssertions.That(() => entries[1].GetProperty("stepId").GetString().Should().Be("step-2"));
        MSTestAssertions.That(() => entries[3].GetProperty("isTimeout").GetBoolean().Should().BeTrue());
        MSTestAssertions.That(() => root.GetProperty("isStuck").GetBoolean().Should().BeTrue());
        MSTestAssertions.That(() => root.GetProperty("stuckAfterSeconds").GetDouble().Should().Be(600));
        var deadLetters = root.GetProperty("deadLetters");
        MSTestAssertions.That(() => deadLetters.GetArrayLength().Should().Be(1));
        MSTestAssertions.That(() => deadLetters[0].GetProperty("key").GetString().Should().Be("dl-1"));
        MSTestAssertions.That(() => deadLetters[0].GetProperty("detailUrl").GetString().Should().Contain("/api/dead-letters/dl-1"));
        MSTestAssertions.That(() => stores.Timeline.LastStateType.Should().Be("Fake.ReserveStock"));
        MSTestAssertions.That(() => stores.Timeline.LastLimit.Should().Be(200));
        MSTestAssertions.That(() => stores.DeadLetters.LastFilter!.CorrelationId.Should().Be("saga-1"));
    }

    [TestMethod]
    public async Task SagaTimeline_ReturnsNotFoundForAMissingSagaAsync() {
        // Arrange
        await using var app = await StartAppAsync();
        using var client = app.GetTestClient();

        // Act
        var response = await client.GetAsync("/_cqrs/admin/api/sagas/timeline/ReserveStock/missing", TestContext!.CancellationToken);

        // Assert
        MSTestAssertions.That(() => response.StatusCode.Should().Be(HttpStatusCode.NotFound));
    }

    [TestMethod]
    public async Task Snapshot_StuckFilterExcludesTerminalAndFreshSagasAsync() {
        // Arrange
        await using var app = await StartAppAsync();
        using var client = app.GetTestClient();
        var stores = app.Services.GetRequiredService<AdminStores>();
        stores.Sagas.Rows.Clear();
        stores.Sagas.Rows.Add(Row("stuck-1", "saga", "active"));
        stores.Sagas.Rows.Add(Row("fresh-1", "saga", "active", timestamp: DateTimeOffset.UtcNow));
        stores.Sagas.Rows.Add(Row("done-1", "saga", "Completed"));

        // Act
        var response = await client.GetAsync("/_cqrs/admin/api/snapshot?stuck=true&limit=10", TestContext!.CancellationToken);
        var body = await response.Content.ReadAsStringAsync(TestContext.CancellationToken);
        using var document = JsonDocument.Parse(body);
        var sagas = document.RootElement.GetProperty("sagas");

        // Assert
        MSTestAssertions.That(() => response.StatusCode.Should().Be(HttpStatusCode.OK));
        MSTestAssertions.That(() => sagas.GetArrayLength().Should().Be(1));
        MSTestAssertions.That(() => sagas[0].GetProperty("key").GetString().Should().Be("stuck-1"));
        MSTestAssertions.That(() => stores.Sagas.LastFilter!.Limit.Should().Be(1000));
        MSTestAssertions.That(() => stores.Sagas.LastFilter!.Offset.Should().Be(0));
    }

    [TestMethod]
    public async Task SagaActions_AreDisabledByDefaultAsync() {
        // Arrange
        await using var app = await StartAppAsync();
        using var client = app.GetTestClient();

        // Act
        var list = await client.GetAsync("/_cqrs/admin/api/sagas/ReserveStock/saga-1/actions", TestContext!.CancellationToken);
        var execute = await client.PostAsync(
            "/_cqrs/admin/api/sagas/ReserveStock/saga-1/actions/retry",
            new StringContent(string.Empty),
            TestContext.CancellationToken);
        var snapshot = await client.GetAsync("/_cqrs/admin/api/snapshot", TestContext.CancellationToken);
        using var document = JsonDocument.Parse(await snapshot.Content.ReadAsStringAsync(TestContext.CancellationToken));

        // Assert
        MSTestAssertions.That(() => list.StatusCode.Should().Be(HttpStatusCode.Forbidden));
        MSTestAssertions.That(() => execute.StatusCode.Should().Be(HttpStatusCode.Forbidden));
        MSTestAssertions.That(() => document.RootElement.GetProperty("sagaActionsEnabled").GetBoolean().Should().BeFalse());
    }

    [TestMethod]
    public async Task SagaActions_WhenEnabled_ListAndExecuteDeclaredActionsAsync() {
        // Arrange
        await using var app = await StartAppAsync(options => options.EnableSagaActions = true);
        using var client = app.GetTestClient();
        var stores = app.Services.GetRequiredService<AdminStores>();

        // Act
        var list = await client.GetAsync("/_cqrs/admin/api/sagas/ReserveStock/saga-1/actions", TestContext!.CancellationToken);
        var listBody = await list.Content.ReadAsStringAsync(TestContext.CancellationToken);
        using var listDocument = JsonDocument.Parse(listBody);
        var execute = await client.PostAsync(
            "/_cqrs/admin/api/sagas/ReserveStock/saga-1/actions/retry",
            new StringContent(string.Empty),
            TestContext.CancellationToken);
        var executeBody = await execute.Content.ReadAsStringAsync(TestContext.CancellationToken);

        // Assert
        MSTestAssertions.That(() => list.StatusCode.Should().Be(HttpStatusCode.OK));
        MSTestAssertions.That(() => listDocument.RootElement.GetProperty("actions").GetArrayLength().Should().Be(2));
        MSTestAssertions.That(() => listDocument.RootElement.GetProperty("state").GetString().Should().Be("active"));
        MSTestAssertions.That(() => execute.StatusCode.Should().Be(HttpStatusCode.OK));
        MSTestAssertions.That(() => executeBody.Should().Contain("\"executed\":true"));
        MSTestAssertions.That(() => stores.Sagas.LastAction.GetValueOrDefault().Actor.Should().Be("cqrs-admin-api"));
        MSTestAssertions.That(() => stores.Sagas.LastAction.GetValueOrDefault().Action.Should().Be("retry"));
    }

    [TestMethod]
    public async Task SagaActions_RequireAuthorizationForRemoteCallersAsync() {
        // Arrange
        await using var app = await StartAppAsync(
            options => {
                options.AllowRemote = true;
                options.AuthorizationPolicy = "operations";
                options.EnableSagaActions = true;
            },
            remote: true,
            configureServices: AddTestAuthentication,
            enableAuthorization: true);
        using var client = app.GetTestClient();
        var stores = app.Services.GetRequiredService<AdminStores>();

        // Act
        var anonymousList = await client.GetAsync("/_cqrs/admin/api/sagas/ReserveStock/saga-1/actions", TestContext!.CancellationToken);
        using var authenticatedList = new HttpRequestMessage(HttpMethod.Get, "/_cqrs/admin/api/sagas/ReserveStock/saga-1/actions");
        authenticatedList.Headers.Add(TestAuthHandler.UserHeader, "operator");
        var listed = await client.SendAsync(authenticatedList, TestContext.CancellationToken);
        using var authenticatedExecute = new HttpRequestMessage(HttpMethod.Post, "/_cqrs/admin/api/sagas/ReserveStock/saga-1/actions/retry");
        authenticatedExecute.Headers.Add(TestAuthHandler.UserHeader, "operator");
        authenticatedExecute.Content = new StringContent(string.Empty);
        var executed = await client.SendAsync(authenticatedExecute, TestContext.CancellationToken);

        // Assert
        MSTestAssertions.That(() => anonymousList.StatusCode.Should().Be(HttpStatusCode.Unauthorized));
        MSTestAssertions.That(() => listed.StatusCode.Should().Be(HttpStatusCode.OK));
        MSTestAssertions.That(() => executed.StatusCode.Should().Be(HttpStatusCode.OK));
        MSTestAssertions.That(() => stores.Sagas.LastAction.GetValueOrDefault().Actor.Should().Be("operator"));
    }

    [TestMethod]
    public async Task UnregisteredStores_AreReportedWithoutFailingTheSnapshotAsync() {
        // Arrange
        await using var app = await StartAppAsync(registerStores: false);
        using var client = app.GetTestClient();

        // Act
        var snapshot = await client.GetAsync("/_cqrs/admin/api/snapshot", TestContext!.CancellationToken);
        var detail = await client.GetAsync("/_cqrs/admin/api/outbox/outbox-1", TestContext!.CancellationToken);
        var timeline = await client.GetAsync("/_cqrs/admin/api/sagas/timeline/ReserveStock/saga-1", TestContext!.CancellationToken);
        var inboxDetail = await client.GetAsync("/_cqrs/admin/api/inbox/inbox-1", TestContext.CancellationToken);
        var schedulerDetail = await client.GetAsync("/_cqrs/admin/api/scheduler/sched-1", TestContext.CancellationToken);
        var jobsDetail = await client.GetAsync("/_cqrs/admin/api/jobs/job-1", TestContext.CancellationToken);
        var body = await snapshot.Content.ReadAsStringAsync(TestContext.CancellationToken);
        using var document = JsonDocument.Parse(body);
        var root = document.RootElement;

        // Assert
        MSTestAssertions.That(() => snapshot.StatusCode.Should().Be(HttpStatusCode.OK));
        MSTestAssertions.That(() => root.GetProperty("outbox").GetArrayLength().Should().Be(0));
        MSTestAssertions.That(() => root.GetProperty("deadLetters").GetArrayLength().Should().Be(0));
        MSTestAssertions.That(() => root.GetProperty("deferred").GetArrayLength().Should().Be(0));
        MSTestAssertions.That(() => root.GetProperty("inbox").GetArrayLength().Should().Be(0));
        MSTestAssertions.That(() => root.GetProperty("scheduler").GetArrayLength().Should().Be(0));
        MSTestAssertions.That(() => root.GetProperty("jobs").GetArrayLength().Should().Be(0));
        MSTestAssertions.That(() => root.GetProperty("sagas").GetArrayLength().Should().Be(0));
        MSTestAssertions.That(() => root.GetProperty("stores").EnumerateArray().All(store => !store.GetProperty("registered").GetBoolean()).Should().BeTrue());
        MSTestAssertions.That(() => detail.StatusCode.Should().Be(HttpStatusCode.NotImplemented));
        MSTestAssertions.That(() => timeline.StatusCode.Should().Be(HttpStatusCode.NotImplemented));
        MSTestAssertions.That(() => inboxDetail.StatusCode.Should().Be(HttpStatusCode.NotImplemented));
        MSTestAssertions.That(() => schedulerDetail.StatusCode.Should().Be(HttpStatusCode.NotImplemented));
        MSTestAssertions.That(() => jobsDetail.StatusCode.Should().Be(HttpStatusCode.NotImplemented));
    }

    private static async Task<WebApplication> StartAppAsync(
        Action<CqrsAdminOptions>? configure = null,
        bool remote = false,
        bool registerStores = true,
        Action<IServiceCollection>? configureServices = null,
        bool enableAuthorization = false) {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = Environments.Development });
        builder.WebHost.UseTestServer();

        if(registerStores) {
            var stores = new AdminStores();
            builder.Services.AddSingleton(stores);
            builder.Services.AddSingleton<IOutboxAdminStore>(stores.Outbox);
            builder.Services.AddSingleton<IDeadLetterAdminStore>(stores.DeadLetters);
            builder.Services.AddSingleton<IDeferredAdminStore>(stores.Deferred);
            builder.Services.AddSingleton<IInboxAdminStore>(stores.Inbox);
            builder.Services.AddSingleton<ISchedulerAdminStore>(stores.Scheduler);
            builder.Services.AddSingleton<IJobAdminStore>(stores.Jobs);
            builder.Services.AddSingleton<ISagaAdminStore>(stores.Sagas);
            builder.Services.AddSingleton<ISagaAdminCatalog>(stores.Catalog);
            builder.Services.AddSingleton<ISagaTimelineStore>(stores.Timeline);
        }

        builder.Services.AddCqrsAdminDashboard(configure);
        configureServices?.Invoke(builder.Services);

        var app = builder.Build();
        if(remote) {
            app.Use(async (context, next) => {
                context.Connection.RemoteIpAddress = IPAddress.Parse("203.0.113.9");
                await next(context).ConfigureAwait(false);
            });
        }

        if(enableAuthorization) {
            app.UseAuthentication();
            app.UseAuthorization();
        }

        app.MapCqrsAdminDashboard();
        await app.StartAsync();
        return app;
    }

    private static void AddTestAuthentication(IServiceCollection services) {
        services.AddAuthentication(TestAuthHandler.SchemeName)
            .AddScheme<AuthenticationSchemeOptions, TestAuthHandler>(TestAuthHandler.SchemeName, configureOptions: null);
        services.AddAuthorizationBuilder()
            .AddPolicy("operations", policy => policy.RequireAuthenticatedUser());
    }

    private sealed class TestAuthHandler(
        IOptionsMonitor<AuthenticationSchemeOptions> options,
        ILoggerFactory logger,
        UrlEncoder encoder) : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder) {
        internal const string SchemeName = "Test";
        internal const string UserHeader = "X-Test-User";
        internal const string RoleHeader = "X-Test-Role";

        protected override Task<AuthenticateResult> HandleAuthenticateAsync() {
            if(!Request.Headers.TryGetValue(UserHeader, out var user) || string.IsNullOrWhiteSpace(user)) {
                return Task.FromResult(AuthenticateResult.NoResult());
            }

            var claims = new List<Claim> { new(ClaimTypes.Name, user.ToString()) };
            if(Request.Headers.TryGetValue(RoleHeader, out var role) && !string.IsNullOrWhiteSpace(role)) {
                claims.Add(new Claim(ClaimTypes.Role, role.ToString()));
            }

            var principal = new ClaimsPrincipal(new ClaimsIdentity(claims, SchemeName));
            return Task.FromResult(AuthenticateResult.Success(new AuthenticationTicket(principal, SchemeName)));
        }
    }

    private sealed class AdminStores {
        public FakeOutbox Outbox { get; } = new();

        public FakeDeadLetters DeadLetters { get; } = new();

        public FakeDeferred Deferred { get; } = new();

        public FakeInbox Inbox { get; } = new();

        public FakeScheduler Scheduler { get; } = new();

        public FakeJobs Jobs { get; } = new();

        public FakeSagas Sagas { get; } = new();

        public FakeSagaCatalog Catalog { get; } = new();

        public FakeSagaTimelineStore Timeline { get; } = new();
    }

    private sealed class FakeOutbox : IOutboxAdminStore {
        public AdminMessageFilter? LastFilter { get; private set; }

        public Task<IReadOnlyList<AdminMessageSummary>> ListAsync(AdminMessageFilter filter, CancellationToken cancellationToken = default) {
            LastFilter = filter;
            return Task.FromResult<IReadOnlyList<AdminMessageSummary>>([Row("outbox-1", "outbox")]);
        }

        public Task<AdminMessageDetails?> GetAsync(string key, CancellationToken cancellationToken = default) =>
            Task.FromResult<AdminMessageDetails?>(new AdminMessageDetails(Row(key, "outbox"), "{\"orderId\":1}"));

        public Task<AdminReplayResult> ReplayAsync(string actor, string key, CancellationToken cancellationToken = default) =>
            Task.FromResult(new AdminReplayResult(key, true, true));

        public Task<AdminPurgeResult> PurgeAsync(string actor, AdminMessageFilter filter, AdminPurgeOptions options, CancellationToken cancellationToken = default) =>
            Task.FromResult(new AdminPurgeResult(0, 0, true));
    }

    private sealed class FakeDeadLetters : IDeadLetterAdminStore {
        public AdminMessageFilter? LastFilter { get; private set; }

        public (string Actor, string Key)? LastReplay { get; private set; }

        public Task<IReadOnlyList<AdminMessageSummary>> ListAsync(AdminMessageFilter filter, CancellationToken cancellationToken = default) {
            LastFilter = filter;
            return Task.FromResult<IReadOnlyList<AdminMessageSummary>>([Row("dl-1", "dead-letter", "failed", attempts: 3, error: "boom")]);
        }

        public Task<AdminMessageDetails?> GetAsync(string key, CancellationToken cancellationToken = default) =>
            Task.FromResult<AdminMessageDetails?>(new AdminMessageDetails(
                Row(key, "dead-letter", "failed", attempts: 3, error: "boom"),
                "{\"orderId\":1}",
                new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) {
                    ["Authorization"] = "Bearer secret-token",
                    ["traceparent"] = "00-abc-def-01",
                }));

        public Task<AdminReplayResult> ReplayAsync(string actor, string key, CancellationToken cancellationToken = default) {
            LastReplay = (actor, key);
            return Task.FromResult(new AdminReplayResult(key, true, true));
        }

        public Task<AdminPurgeResult> PurgeAsync(string actor, AdminMessageFilter filter, AdminPurgeOptions options, CancellationToken cancellationToken = default) =>
            Task.FromResult(new AdminPurgeResult(0, 0, true));
    }

    private sealed class FakeDeferred : IDeferredAdminStore {
        public AdminMessageFilter? LastFilter { get; private set; }

        public Task<IReadOnlyList<AdminMessageSummary>> ListAsync(AdminMessageFilter filter, CancellationToken cancellationToken = default) {
            LastFilter = filter;
            return Task.FromResult<IReadOnlyList<AdminMessageSummary>>([Row("def-1", "deferred", "scheduled")]);
        }

        public Task<AdminMessageDetails?> GetAsync(string key, CancellationToken cancellationToken = default) =>
            Task.FromResult<AdminMessageDetails?>(new AdminMessageDetails(Row(key, "deferred", "scheduled"), "{\"orderId\":1}"));

        public Task<AdminOperationResult> CancelAsync(string actor, string key, CancellationToken cancellationToken = default) =>
            Task.FromResult(new AdminOperationResult(key, true));

        public Task<AdminOperationResult> RescheduleAsync(string actor, string key, DateTimeOffset dueUtc, CancellationToken cancellationToken = default) =>
            Task.FromResult(new AdminOperationResult(key, true));
    }

    private sealed class FakeInbox : IInboxAdminStore {
        public AdminMessageFilter? LastFilter { get; private set; }

        public string? LastTenant { get; private set; }

        public Task<IReadOnlyList<AdminMessageSummary>> ListAsync(AdminMessageFilter filter, CancellationToken cancellationToken = default) {
            LastFilter = filter;
            return Task.FromResult<IReadOnlyList<AdminMessageSummary>>([Row("inbox-1", "inbox", "processed")]);
        }

        public Task<AdminMessageDetails?> GetAsync(string messageId, string? tenantId = null, CancellationToken cancellationToken = default) {
            LastTenant = tenantId;
            return Task.FromResult<AdminMessageDetails?>(new AdminMessageDetails(Row(messageId, "inbox", "processed"), null));
        }
    }

    private sealed class FakeScheduler : ISchedulerAdminStore {
        public AdminMessageFilter? LastFilter { get; private set; }

        public string? LastTenant { get; private set; }

        public Task<IReadOnlyList<AdminMessageSummary>> ListAsync(AdminMessageFilter filter, CancellationToken cancellationToken = default) {
            LastFilter = filter;
            return Task.FromResult<IReadOnlyList<AdminMessageSummary>>([Row("sched-1", "scheduler", "scheduled")]);
        }

        public Task<AdminMessageDetails?> GetAsync(string key, string? tenantId = null, CancellationToken cancellationToken = default) {
            LastTenant = tenantId;
            return Task.FromResult<AdminMessageDetails?>(new AdminMessageDetails(Row(key, "scheduler", "scheduled"), "scheduled payload"));
        }
    }

    private sealed class FakeJobs : IJobAdminStore {
        public AdminMessageFilter? LastFilter { get; private set; }

        public Task<IReadOnlyList<AdminMessageSummary>> ListAsync(AdminMessageFilter filter, CancellationToken cancellationToken = default) {
            LastFilter = filter;
            return Task.FromResult<IReadOnlyList<AdminMessageSummary>>([Row("job-1", "jobs", "queued")]);
        }

        public Task<AdminMessageDetails?> GetAsync(string jobId, CancellationToken cancellationToken = default) =>
            Task.FromResult<AdminMessageDetails?>(new AdminMessageDetails(Row(jobId, "jobs", "queued"), "job payload"));
    }

    private sealed class FakeSagas : ISagaAdminStore {
        public List<AdminMessageSummary> Rows { get; } = [Row("saga-1", "saga", "active")];

        public AdminMessageFilter? LastFilter { get; private set; }

        public (string Actor, string Action)? LastAction { get; private set; }

        public Task<IReadOnlyList<AdminMessageSummary>> ListAsync(AdminMessageFilter filter, CancellationToken cancellationToken = default) {
            LastFilter = filter;
            return Task.FromResult<IReadOnlyList<AdminMessageSummary>>(
                Rows.Take(Math.Clamp(filter.Limit, 1, 1000)).ToArray());
        }

        public Task<AdminMessageDetails?> GetAsync(string stateType, string sagaId, CancellationToken cancellationToken = default) {
            var row = Rows.FirstOrDefault(item => string.Equals(item.Key, sagaId, StringComparison.Ordinal));

            return Task.FromResult(row is null ? null : new AdminMessageDetails(row, "{\"step\":2}"));
        }

        public Task<AdminOperationResult> MarkTerminalAsync(string actor, string stateType, string sagaId, CancellationToken cancellationToken = default) =>
            Task.FromResult(new AdminOperationResult(sagaId, true));

        public Task<SagaActionExecutionResult> ExecuteActionAsync(
            string actor,
            string stateType,
            string sagaId,
            string action,
            CancellationToken cancellationToken = default) {
            LastAction = (actor, action);

            return Task.FromResult(new SagaActionExecutionResult(sagaId, action, Found: true, Executed: true));
        }
    }

    private sealed class FakeSagaCatalog : ISagaAdminCatalog {
        public bool IsTerminal(string stateType, string state) =>
            string.Equals(state, "Completed", StringComparison.Ordinal) ||
            string.Equals(state, "Faulted", StringComparison.Ordinal);

        public string? ResolveStateType(string stateType) =>
            string.Equals(stateType, "ReserveStock", StringComparison.Ordinal) ? "Fake.ReserveStock" : stateType;

        public IReadOnlyList<SagaOperationalActionInfo> GetActions(string stateType) => [
            new SagaOperationalActionInfo("retry", SagaOperationalActionKind.Retry, AllowedState: "active"),
            new SagaOperationalActionInfo("terminate", SagaOperationalActionKind.Terminate, TargetState: "Faulted"),
        ];
    }

    private sealed class FakeSagaTimelineStore : ISagaTimelineStore {
        public List<SagaTimelineEntry> Entries { get; } = [];

        public string? LastStateType { get; private set; }

        public string? LastSagaId { get; private set; }

        public int LastLimit { get; private set; }

        public Task AppendAsync(SagaTimelineEntry entry, CancellationToken cancellationToken = default) {
            Entries.Add(entry);

            return Task.CompletedTask;
        }

        public Task<IReadOnlyList<SagaTimelineEntry>> ListAsync(
            string stateType,
            string sagaId,
            int limit = 200,
            CancellationToken cancellationToken = default) {
            LastStateType = stateType;
            LastSagaId = sagaId;
            LastLimit = limit;

            var rows = Entries
                .Where(entry => string.Equals(entry.StateType, stateType, StringComparison.Ordinal) &&
                                string.Equals(entry.SagaId, sagaId, StringComparison.Ordinal))
                .Take(limit)
                .ToArray();

            return Task.FromResult<IReadOnlyList<SagaTimelineEntry>>(rows);
        }
    }

    private static AdminMessageSummary Row(
        string key,
        string store,
        string status = "pending",
        int attempts = 1,
        string? error = null,
        DateTimeOffset? timestamp = null) => new(
            key,
            store,
            "ReserveStock",
            "acme",
            status,
            timestamp ?? new DateTimeOffset(2026, 12, 5, 10, 0, 0, TimeSpan.Zero),
            attempts,
            error is null ? null : "InvalidOperationException",
            error);
}
