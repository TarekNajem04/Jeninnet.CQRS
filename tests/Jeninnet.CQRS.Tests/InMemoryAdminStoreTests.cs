//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//
using System.Text;
using Jeninnet.CQRS.Administration;

namespace Jeninnet.CQRS.Tests;

/// <summary>In-memory admin projections for the inbox, scheduler, and jobs stores.</summary>
[TestClass]
public sealed class InMemoryAdminStoreTests {
    public TestContext? TestContext { get; set; }

    [TestMethod]
    public async Task Inbox_Admin_UsesTheInMemoryStoreAsync() {
        var services = new ServiceCollection();
        services.AddCqrsInbox();
        await using var provider = services.BuildServiceProvider();
        var store = provider.GetRequiredService<IInboxStore>();
        var now = DateTimeOffset.UtcNow;

        await store.TryBeginAsync(new InboxMessage("inbox-1", now, null, "acme"), TestContext!.CancellationToken).ConfigureAwait(false);
        await store.CompleteAsync("inbox-1", "acme", "hash", now, TestContext.CancellationToken).ConfigureAwait(false);

        var admin = provider.GetRequiredService<IInboxAdminStore>();
        var rows = await admin.ListAsync(
            new AdminMessageFilter { TenantId = "acme", Status = "processed" },
            TestContext.CancellationToken).ConfigureAwait(false);
        var details = await admin.GetAsync("inbox-1", "acme", TestContext.CancellationToken).ConfigureAwait(false);

        MSTestAssertions.That(() => rows.Should().HaveCount(1));
        MSTestAssertions.That(() => rows[0].Store.Should().Be("inbox"));
        MSTestAssertions.That(() => rows[0].Status.Should().Be("processed"));
        MSTestAssertions.That(() => details.Should().NotBeNull());
        MSTestAssertions.That(() => details!.Payload.Should().BeNull());
    }

    [TestMethod]
    public async Task Scheduler_Admin_UsesTheInMemoryStoreAsync() {
        var services = new ServiceCollection();
        services.AddCqrsScheduler();
        await using var provider = services.BuildServiceProvider();
        var store = provider.GetRequiredService<ISchedulerStore>();
        var now = DateTimeOffset.UtcNow;
        var message = new ScheduledMessage(
            "sched-1",
            typeof(AdminPing).AssemblyQualifiedName ?? nameof(AdminPing),
            "application/json",
            Encoding.UTF8.GetBytes("{\"value\":\"scheduled payload\"}"),
            ScheduledMessageKind.OneShot,
            now.AddHours(1),
            now,
            CronExpression: null,
            TimeZoneId: null,
            Attempts: 0,
            Version: 0,
            TenantId: "acme");

        await store.TryAddAsync(message, TestContext!.CancellationToken).ConfigureAwait(false);

        var admin = provider.GetRequiredService<ISchedulerAdminStore>();
        var rows = await admin.ListAsync(
            new AdminMessageFilter { TenantId = "acme", Status = "scheduled" },
            TestContext.CancellationToken).ConfigureAwait(false);
        var details = await admin.GetAsync("sched-1", "acme", TestContext.CancellationToken).ConfigureAwait(false);

        MSTestAssertions.That(() => rows.Should().HaveCount(1));
        MSTestAssertions.That(() => rows[0].Store.Should().Be("scheduler"));
        MSTestAssertions.That(() => rows[0].Status.Should().Be("scheduled"));
        MSTestAssertions.That(() => details.Should().NotBeNull());
        MSTestAssertions.That(() => details!.Payload.Should().Contain("scheduled payload"));
    }

    [TestMethod]
    public async Task Jobs_Admin_UsesTheInMemoryStoreAsync() {
        var services = new ServiceCollection();
        services.AddCqrsJobs();
        await using var provider = services.BuildServiceProvider();
        var store = provider.GetRequiredService<IJobStore>();
        var now = DateTimeOffset.UtcNow;

        var created = await store.CreateAsync(new JobRecord {
            JobId = "job-1",
            JobType = typeof(AdminPing).AssemblyQualifiedName ?? nameof(AdminPing),
            Payload = Encoding.UTF8.GetBytes("{\"value\":\"job payload\"}"),
            TenantId = "acme",
            Status = JobStatus.Queued,
            CreatedAtUtc = now,
            UpdatedAtUtc = now,
            NextAttemptUtc = now,
            MaxAttempts = 3,
        }, TestContext!.CancellationToken).ConfigureAwait(false);

        var admin = provider.GetRequiredService<IJobAdminStore>();
        var rows = await admin.ListAsync(
            new AdminMessageFilter { TenantId = "acme", Status = "queued" },
            TestContext.CancellationToken).ConfigureAwait(false);
        var details = await admin.GetAsync(created.JobId, TestContext.CancellationToken).ConfigureAwait(false);

        MSTestAssertions.That(() => rows.Should().HaveCount(1));
        MSTestAssertions.That(() => rows[0].Store.Should().Be("jobs"));
        MSTestAssertions.That(() => rows[0].Status.Should().Be("queued"));
        MSTestAssertions.That(() => details.Should().NotBeNull());
        MSTestAssertions.That(() => details!.Payload.Should().Contain("job payload"));
    }

    public sealed record AdminPing(string Value) : ICommand;
}
