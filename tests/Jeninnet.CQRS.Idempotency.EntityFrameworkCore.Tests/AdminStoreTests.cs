//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//

using System.Security.Cryptography;

namespace Jeninnet.CQRS.Idempotency.EntityFrameworkCore.Tests;

[TestClass]
public class AdminStoreTests {
    public TestContext? TestContext { get; set; }

    [TestMethod]
    public async Task DeadLetter_Admin_List_Inspect_And_Confirmed_PurgeAsync() {
        var file = NewDbFile();
        try {
            await using var provider = await BuildHostAsync(file).ConfigureAwait(false);
            var now = DateTimeOffset.UtcNow;
            var cancellationToken = TestContext!.CancellationToken;
            var store = provider.GetRequiredService<IDeadLetterStore>();
            var key = await store.RecordAsync(
                new DeferredEnvelope<AdminPing>(new AdminPing("dead"), now, null),
                new InvalidOperationException("boom"),
                now,
                cancellationToken).ConfigureAwait(false);

            var admin = provider.GetRequiredService<IDeadLetterAdminStore>();
            var filter = new AdminMessageFilter { MessageType = "AdminPing", Limit = 10 };
            var listed = await admin.ListAsync(filter, cancellationToken).ConfigureAwait(false);
            MSTestAssertions.That(() => listed.Should().HaveCount(1));
            MSTestAssertions.That(() => listed[0].Store.Should().Be("dead-letter"));
            MSTestAssertions.That(() => listed[0].Status.Should().Be("failed"));
            MSTestAssertions.That(() => listed[0].ErrorMessage.Should().Contain("boom"));

            var details = await admin.GetAsync(key, cancellationToken).ConfigureAwait(false);
            MSTestAssertions.That(() => details.Should().NotBeNull());
            MSTestAssertions.That(() => details!.Payload.Should().Contain("dead"));

            var dryRun = await admin.PurgeAsync("tester", filter, new AdminPurgeOptions { DryRun = true }, cancellationToken).ConfigureAwait(false);
            MSTestAssertions.That(() => dryRun.Matched.Should().Be(1));
            MSTestAssertions.That(() => dryRun.Removed.Should().Be(0));
            var stillThere = await admin.GetAsync(key, cancellationToken).ConfigureAwait(false);
            MSTestAssertions.That(() => stillThere.Should().NotBeNull());

            var rejected = await CaptureAsync(() => admin.PurgeAsync(
                "tester",
                filter,
                new AdminPurgeOptions { DryRun = false, Confirm = false },
                cancellationToken)).ConfigureAwait(false);
            MSTestAssertions.That(() => rejected.Should().BeOfType<InvalidOperationException>());

            var confirmed = await admin.PurgeAsync("tester", filter, new AdminPurgeOptions { DryRun = false, Confirm = true }, cancellationToken).ConfigureAwait(false);
            MSTestAssertions.That(() => confirmed.Removed.Should().Be(1));
            var purged = await admin.GetAsync(key, cancellationToken).ConfigureAwait(false);
            MSTestAssertions.That(() => purged.Should().BeNull());

            var audit = (InMemoryAdminAuditSink)provider.GetRequiredService<IAdminAuditSink>();
            MSTestAssertions.That(() => audit.Records.Should().Contain(record => record.Operation == "purge" && record.Success && record.Target is null));
            MSTestAssertions.That(() => audit.Records.Should().Contain(record => record.Operation == "purge" && !record.Success && record.Error == "confirmation required"));
        }
        finally {
            TryDelete(file);
        }
    }

    [TestMethod]
    public async Task DeadLetter_Admin_Replay_Runs_Handler_And_Removes_EntryAsync() {
        var file = NewDbFile();
        try {
            await using var provider = await BuildHostAsync(file).ConfigureAwait(false);
            var now = DateTimeOffset.UtcNow;
            var cancellationToken = TestContext!.CancellationToken;
            var store = provider.GetRequiredService<IDeadLetterStore>();
            var key = await store.RecordAsync(
                new DeferredEnvelope<AdminPing>(new AdminPing("replay-admin"), now, null),
                new InvalidOperationException("boom"),
                now,
                cancellationToken).ConfigureAwait(false);

            var admin = provider.GetRequiredService<IDeadLetterAdminStore>();
            var dispatcher = provider.GetRequiredService<IDeferredDispatcher>();
            var hosted = (IHostedService)dispatcher;
            await hosted.StartAsync(cancellationToken).ConfigureAwait(false);
            try {
                var replay = await admin.ReplayAsync("tester", key, cancellationToken).ConfigureAwait(false);
                MSTestAssertions.That(() => replay.Replayed.Should().BeTrue());

                var calls = provider.GetRequiredService<List<string>>();
                await SpinUntilAsync(() => Task.FromResult(calls.Count == 1), "replayed admin command", cancellationToken).ConfigureAwait(false);
                MSTestAssertions.That(() => calls.Should().Equal(["replay-admin"]));

                await SpinUntilAsync(
                    async () => await admin.GetAsync(key, cancellationToken).ConfigureAwait(false) is null,
                    "dead-letter removal",
                    cancellationToken).ConfigureAwait(false);
                var entry = await admin.GetAsync(key, cancellationToken).ConfigureAwait(false);
                MSTestAssertions.That(() => entry.Should().BeNull());

                var audit = (InMemoryAdminAuditSink)provider.GetRequiredService<IAdminAuditSink>();
                var record = audit.Records.Single(item => item.Operation == "replay");
                MSTestAssertions.That(() => record.Success.Should().BeTrue());
                MSTestAssertions.That(() => record.Actor.Should().Be("tester"));
                MSTestAssertions.That(() => record.Target.Should().Be(key));

                // The audit record carries identity and a filter, never the message payload or headers.
                MSTestAssertions.That(() => record.Filter.MessageType.Should().BeNull());
                MSTestAssertions.That(() => record.Filter.CorrelationId.Should().BeNull());
                MSTestAssertions.That(() => record.Error.Should().BeNull());
            }
            finally {
                await hosted.StopAsync(default).ConfigureAwait(false);
            }
        }
        finally {
            TryDelete(file);
        }
    }

    [TestMethod]
    public async Task Outbox_Admin_List_Replay_And_PurgeAsync() {
        var file = NewDbFile();
        try {
            await using var provider = await BuildHostAsync(file).ConfigureAwait(false);
            var now = DateTimeOffset.UtcNow;
            var cancellationToken = TestContext!.CancellationToken;
            var store = provider.GetRequiredService<IOutboxStore>();
            var key = await store.StageAsync(
                new DeferredEnvelope<AdminPing>(new AdminPing("outbox"), now, null),
                cancellationToken).ConfigureAwait(false);

            var admin = provider.GetRequiredService<IOutboxAdminStore>();
            var filter = new AdminMessageFilter { MessageType = "AdminPing", Status = "pending", Limit = 10 };
            var listed = await admin.ListAsync(filter, cancellationToken).ConfigureAwait(false);
            MSTestAssertions.That(() => listed.Should().HaveCount(1));
            MSTestAssertions.That(() => listed[0].Store.Should().Be("outbox"));
            MSTestAssertions.That(() => listed[0].Status.Should().Be("pending"));

            var details = await admin.GetAsync(key, cancellationToken).ConfigureAwait(false);
            MSTestAssertions.That(() => details!.Payload.Should().Contain("outbox"));

            var replay = await admin.ReplayAsync("tester", key, cancellationToken).ConfigureAwait(false);
            MSTestAssertions.That(() => replay.Replayed.Should().BeTrue());

            var confirmed = await admin.PurgeAsync("tester", filter, new AdminPurgeOptions { DryRun = false, Confirm = true }, cancellationToken).ConfigureAwait(false);
            MSTestAssertions.That(() => confirmed.Removed.Should().Be(1));
            var purged = await admin.GetAsync(key, cancellationToken).ConfigureAwait(false);
            MSTestAssertions.That(() => purged.Should().BeNull());
        }
        finally {
            TryDelete(file);
        }
    }

    [TestMethod]
    public async Task Deferred_Admin_List_Reschedule_And_CancelAsync() {
        var file = NewDbFile();
        try {
            await using var provider = await BuildHostAsync(file).ConfigureAwait(false);
            var now = DateTimeOffset.UtcNow;
            var cancellationToken = TestContext!.CancellationToken;
            var store = provider.GetRequiredService<IDeferredStore>();
            var key = await store.StageAsync(
                new DeferredEnvelope<AdminPing>(new AdminPing("deferred"), now.AddHours(1), null),
                cancellationToken).ConfigureAwait(false);

            var admin = provider.GetRequiredService<IDeferredAdminStore>();
            var filter = new AdminMessageFilter { MessageType = "AdminPing", Status = "scheduled", Limit = 10 };
            var listed = await admin.ListAsync(filter, cancellationToken).ConfigureAwait(false);
            MSTestAssertions.That(() => listed.Should().HaveCount(1));
            MSTestAssertions.That(() => listed[0].Store.Should().Be("deferred"));

            var newDue = now.AddHours(2);
            var rescheduled = await admin.RescheduleAsync("tester", key, newDue, cancellationToken).ConfigureAwait(false);
            MSTestAssertions.That(() => rescheduled.Success.Should().BeTrue());
            var details = await admin.GetAsync(key, cancellationToken).ConfigureAwait(false);
            MSTestAssertions.That(() => details!.Summary.TimestampUtc.Should().Be(newDue));

            var cancelled = await admin.CancelAsync("tester", key, cancellationToken).ConfigureAwait(false);
            MSTestAssertions.That(() => cancelled.Success.Should().BeTrue());
            var purged = await admin.GetAsync(key, cancellationToken).ConfigureAwait(false);
            MSTestAssertions.That(() => purged.Should().BeNull());
        }
        finally {
            TryDelete(file);
        }
    }

    [TestMethod]
    public async Task Inbox_Admin_ListsStatusesAndReadsOneRowAsync() {
        var file = NewDbFile();
        try {
            await using var provider = await BuildHostAsync(file).ConfigureAwait(false);
            var now = DateTimeOffset.UtcNow;
            var cancellationToken = TestContext!.CancellationToken;
            var store = provider.GetRequiredService<IInboxStore>();

            await store.TryBeginAsync(new InboxMessage("inbox-1", now, null, "acme"), cancellationToken).ConfigureAwait(false);
            await store.CompleteAsync("inbox-1", "acme", "hash-1", now, cancellationToken).ConfigureAwait(false);
            await store.TryBeginAsync(new InboxMessage("inbox-2", now, null, "acme"), cancellationToken).ConfigureAwait(false);

            var admin = provider.GetRequiredService<IInboxAdminStore>();
            var processed = await admin.ListAsync(
                new AdminMessageFilter { TenantId = "acme", Status = "processed", Limit = 10 },
                cancellationToken).ConfigureAwait(false);
            var pending = await admin.ListAsync(
                new AdminMessageFilter { TenantId = "acme", Status = "pending", Limit = 10 },
                cancellationToken).ConfigureAwait(false);
            var details = await admin.GetAsync("inbox-1", "acme", cancellationToken).ConfigureAwait(false);

            MSTestAssertions.That(() => processed.Should().HaveCount(1));
            MSTestAssertions.That(() => processed[0].Key.Should().Be("inbox-1"));
            MSTestAssertions.That(() => processed[0].Store.Should().Be("inbox"));
            MSTestAssertions.That(() => processed[0].Status.Should().Be("processed"));
            MSTestAssertions.That(() => pending.Should().HaveCount(1));
            MSTestAssertions.That(() => pending[0].Key.Should().Be("inbox-2"));
            MSTestAssertions.That(() => details.Should().NotBeNull());
            MSTestAssertions.That(() => details!.Payload.Should().BeNull());
        }
        finally {
            TryDelete(file);
        }
    }

    [TestMethod]
    public async Task Scheduler_Admin_ListsAndReadsOneScheduleAsync() {
        var file = NewDbFile();
        try {
            await using var provider = await BuildHostAsync(file).ConfigureAwait(false);
            var now = DateTimeOffset.UtcNow;
            var cancellationToken = TestContext!.CancellationToken;
            var store = provider.GetRequiredService<ISchedulerStore>();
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
            var added = await store.TryAddAsync(message, cancellationToken).ConfigureAwait(false);
            MSTestAssertions.That(() => added.Should().BeTrue());

            var admin = provider.GetRequiredService<ISchedulerAdminStore>();
            var listed = await admin.ListAsync(
                new AdminMessageFilter {
                    TenantId = "acme",
                    MessageType = "AdminPing",
                    Status = "scheduled",
                    Limit = 10,
                },
                cancellationToken).ConfigureAwait(false);
            var details = await admin.GetAsync("sched-1", "acme", cancellationToken).ConfigureAwait(false);

            MSTestAssertions.That(() => listed.Should().HaveCount(1));
            MSTestAssertions.That(() => listed[0].Store.Should().Be("scheduler"));
            MSTestAssertions.That(() => listed[0].Status.Should().Be("scheduled"));
            MSTestAssertions.That(() => listed[0].MessageType.Should().Contain(nameof(AdminPing)));
            MSTestAssertions.That(() => details.Should().NotBeNull());
            MSTestAssertions.That(() => details!.Payload.Should().Contain("scheduled payload"));
        }
        finally {
            TryDelete(file);
        }
    }

    [TestMethod]
    public async Task Jobs_Admin_ListsAndReadsOneJobAsync() {
        var file = NewDbFile();
        try {
            await using var provider = await BuildHostAsync(file).ConfigureAwait(false);
            var now = DateTimeOffset.UtcNow;
            var cancellationToken = TestContext!.CancellationToken;
            var store = provider.GetRequiredService<IJobStore>();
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
            }, cancellationToken).ConfigureAwait(false);

            var admin = provider.GetRequiredService<IJobAdminStore>();
            var listed = await admin.ListAsync(
                new AdminMessageFilter {
                    TenantId = "acme",
                    MessageType = "AdminPing",
                    Status = "queued",
                    Limit = 10,
                },
                cancellationToken).ConfigureAwait(false);
            var details = await admin.GetAsync(created.JobId, cancellationToken).ConfigureAwait(false);

            MSTestAssertions.That(() => listed.Should().HaveCount(1));
            MSTestAssertions.That(() => listed[0].Store.Should().Be("jobs"));
            MSTestAssertions.That(() => listed[0].Status.Should().Be("queued"));
            MSTestAssertions.That(() => details.Should().NotBeNull());
            MSTestAssertions.That(() => details!.Payload.Should().Contain("job payload"));
        }
        finally {
            TryDelete(file);
        }
    }

    [TestMethod]
    public async Task Encrypted_Outbox_RoundTrips_PayloadAsync() {
        var file = NewDbFile();
        try {
            var keys = new StaticEncryptionKeyProvider("k1", new Dictionary<string, byte[]> {
                ["k1"] = RandomNumberGenerator.GetBytes(StaticEncryptionKeyProvider.KeySizeBytes),
            });
            await using var provider = await BuildHostAsync(file, keys).ConfigureAwait(false);
            var cancellationToken = TestContext!.CancellationToken;
            var store = provider.GetRequiredService<IOutboxStore>();

            var key = await store.StageAsync(
                new DeferredEnvelope<AdminPing>(new AdminPing("encrypted"), DateTimeOffset.UtcNow, null),
                cancellationToken).ConfigureAwait(false);
            var rows = await store.ListAsync(cancellationToken).ConfigureAwait(false);
            var (_, notification) = rows.Single(item => item.Key == key);

            MSTestAssertions.That(() => notification.Command.Should().BeOfType<AdminPing>());
            MSTestAssertions.That(() => ((AdminPing)notification.Command).Value.Should().Be("encrypted"));

            using var scope = provider.CreateScope();
            await using var db = scope.ServiceProvider
                .GetRequiredService<IDbContextFactory<IdempotencyDbContext>>()
                .CreateDbContext();
            var stored = await db.OutboxNotifications
                .AsNoTracking()
                .SingleAsync(item => item.Key == key, cancellationToken)
                .ConfigureAwait(false);

            // The durable row must not contain the plaintext payload.
            MSTestAssertions.That(() => stored.Payload.Should().NotContain("encrypted"));
        }
        finally {
            TryDelete(file);
        }
    }

    private static async Task<ServiceProvider> BuildHostAsync(string file, IEncryptionKeyProvider? keys = null) {
        var services = new ServiceCollection();
        services.AddTransient<ICommandDispatcher, CommandDispatcher>();
        services.AddTransient<IQueryDispatcher, QueryDispatcher>();
        services.AddTransient<ICqrsBroker, CqrsBroker>();
        services.AddSingleton(new List<string>());
        services.AddTransient<ICommandHandler<AdminPing>, AdminPingHandler>();
        services.AddCqrsEfNotificationOutbox(builder => builder.UseSqlite($"Data Source={file}"));
        services.AddCqrsEfDeferredDelivery(builder => builder.UseSqlite($"Data Source={file}"));
        services.AddCqrsEfInbox();
        services.AddCqrsEfScheduler();
        services.AddCqrsEfJobs();
        services.AddCqrsEfAdministration();

        if(keys is not null) {
            services.AddCqrsPayloadEncryption(keys);
        }

        var provider = services.BuildServiceProvider();
        using(var scope = provider.CreateScope()) {
            var db = scope.ServiceProvider.GetRequiredService<IDbContextFactory<IdempotencyDbContext>>().CreateDbContext();
            await db.Database.EnsureCreatedAsync().ConfigureAwait(false);
        }

        return provider;
    }

    private static async Task<Exception?> CaptureAsync(Func<Task> action) {
        try {
            await action().ConfigureAwait(false);
            return null;
        }
        catch(Exception exception) {
            return exception;
        }
    }

    private static async Task SpinUntilAsync(Func<Task<bool>> condition, string what, CancellationToken cancellationToken) {
        var started = Stopwatch.StartNew();
        while(!await condition().ConfigureAwait(false)) {
            if(started.Elapsed > TimeSpan.FromSeconds(5)) {
                throw new TimeoutException($"Timed out waiting for {what}.");
            }

            await Task.Delay(25, cancellationToken).ConfigureAwait(false);
        }
    }

    private static string NewDbFile() => Path.Combine(Path.GetTempPath(), $"cqrs73-{Guid.NewGuid():N}.db");

    private static void TryDelete(string file) {
        try {
            File.Delete(file);
        }
        catch(IOException) {
            // The SQLite connection pool may still hold the file; the temp file is harmless.
        }
    }

    public sealed record AdminPing(string Value) : ICommand;

    public sealed class AdminPingHandler(List<string> calls) : ICommandHandler<AdminPing> {
        public Task<Unit> HandleAsync(AdminPing command, CancellationToken cancellationToken) {
            calls.Add(command.Value);
            return Task.FromResult(Unit.Value);
        }
    }
}
