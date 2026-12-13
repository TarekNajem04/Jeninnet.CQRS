//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//
namespace Jeninnet.CQRS.Idempotency.EntityFrameworkCore.Tests;

/// <summary>
/// Runs the shipped SQL Server scripts against a real server. These tests are opt-in through
/// <c>CQRS_SQLSERVER_CONNECTION</c>; the default test run skips them.
/// </summary>
[TestClass]
public sealed class EfIdempotencySqlServerSchemaTests {
    public TestContext? TestContext { get; set; }

    [TestMethod]
    public async Task BaselineScript_CreatesSchemaThatValidatesAndStoresRows() {
        if(!SqlServerSchemaTestDatabase.IsAvailable) {
            MSTestAssertions.That(() => throw new AssertInconclusiveException("Set CQRS_SQLSERVER_CONNECTION to run the SQL Server schema tests."));
            return;
        }

        await using var database = await SqlServerSchemaTestDatabase.CreateAsync(TestContext!.CancellationToken).ConfigureAwait(false);
        var options = new DbContextOptionsBuilder<IdempotencyDbContext>()
            .UseSqlServer(database.ConnectionString)
            .Options;
        var factory = new TestFactory(options);

        await using(var db = await factory.CreateDbContextAsync(TestContext!.CancellationToken).ConfigureAwait(false)) {
            await SqlServerSchemaTestDatabase.ExecuteScriptAsync(db, ReadBaseline(), TestContext!.CancellationToken).ConfigureAwait(false);
        }

        // The baseline stamps version 1 itself, so validation must pass without a migration.
        await new IdempotencySchemaManager(factory).ValidateAsync(TestContext!.CancellationToken).ConfigureAwait(false);

        await using(var db = await factory.CreateDbContextAsync(TestContext!.CancellationToken).ConfigureAwait(false)) {
            db.Inbox.Add(new InboxRecord {
                TenantId = string.Empty,
                MessageId = "baseline-1",
                ReceivedAtUtc = DateTimeOffset.UtcNow,
                Version = 1,
            });
            await db.SaveChangesAsync(TestContext!.CancellationToken).ConfigureAwait(false);
            await MSTestAssertions.ThatAsync(async () => (await db.Inbox.CountAsync(TestContext!.CancellationToken).ConfigureAwait(false)).Should().Be(1)).ConfigureAwait(false);
        }
    }

    [TestMethod]
    public async Task Preview2ShapedDatabase_UpgradesInPlaceAndPreservesData() {
        if(!SqlServerSchemaTestDatabase.IsAvailable) {
            MSTestAssertions.That(() => throw new AssertInconclusiveException("Set CQRS_SQLSERVER_CONNECTION to run the SQL Server schema tests."));
            return;
        }

        await using var database = await SqlServerSchemaTestDatabase.CreateAsync(TestContext!.CancellationToken).ConfigureAwait(false);
        var options = new DbContextOptionsBuilder<IdempotencyDbContext>()
            .UseSqlServer(database.ConnectionString)
            .Options;
        var factory = new TestFactory(options);
        var now = DateTimeOffset.UtcNow;

        await using(var db = await factory.CreateDbContextAsync(TestContext!.CancellationToken).ConfigureAwait(false)) {
            await db.Database.EnsureCreatedAsync(TestContext!.CancellationToken).ConfigureAwait(false);
            db.Inbox.Add(new InboxRecord { TenantId = string.Empty, MessageId = "msg-1", ReceivedAtUtc = now, ProcessedAtUtc = now, Version = 1 });
            db.OutboxNotifications.Add(new OutboxRecord {
                TenantId = string.Empty,
                Key = "outbox-1",
                NotificationType = "test",
                Payload = "{}",
                StagedAtUtc = now,
                Version = 1,
            });
            await db.SaveChangesAsync(TestContext!.CancellationToken).ConfigureAwait(false);

            // Simulate an earlier preview shape: the upgrade script owns these nullable columns.
            await db.Database.ExecuteSqlRawAsync("""
ALTER TABLE [dbo].[DeferredCommands] DROP COLUMN [TraceContext];
ALTER TABLE [dbo].[DeferredCommands] DROP COLUMN [MessageVersion];
ALTER TABLE [dbo].[DeferredCommands] DROP COLUMN [RecurringKey];
ALTER TABLE [dbo].[DeferredCommands] DROP COLUMN [CronExpression];
ALTER TABLE [dbo].[DeferredCommands] DROP COLUMN [TimeZoneId];
ALTER TABLE [dbo].[DeferredCommands] DROP COLUMN [RecurringOverlap];
ALTER TABLE [dbo].[DeadLetters] DROP COLUMN [TraceContext];
ALTER TABLE [dbo].[OutboxNotifications] DROP COLUMN [DeliveryMode];
ALTER TABLE [dbo].[OutboxNotifications] DROP COLUMN [MessageVersion];
ALTER TABLE [dbo].[OutboxNotifications] DROP COLUMN [TraceContext];
ALTER TABLE [dbo].[OutboxNotifications] DROP COLUMN [CompletedAtUtc];
ALTER TABLE [dbo].[ScheduledMessages] DROP COLUMN [TraceContext];
""", TestContext!.CancellationToken).ConfigureAwait(false);

            // No version row: the database predates versioning.
            await db.Database.ExecuteSqlRawAsync("DELETE FROM [dbo].[__CqrsSchemaVersions];", TestContext!.CancellationToken).ConfigureAwait(false);
        }

        // Act: idempotent upgrade scripts, then the version stamp.
        await new IdempotencySchemaManager(factory)
            .MigrateAsync(new DurabilitySchemaOptions { StampCurrentVersionWhenMissing = true }, TestContext!.CancellationToken)
            .ConfigureAwait(false);

        // Assert: rows survive, the restored columns are usable, and the version is stamped.
        await using(var db = await factory.CreateDbContextAsync(TestContext!.CancellationToken).ConfigureAwait(false)) {
            await MSTestAssertions.ThatAsync(async () => (await db.Inbox.SingleAsync(TestContext!.CancellationToken).ConfigureAwait(false)).MessageId.Should().Be("msg-1")).ConfigureAwait(false);

            var outbox = await db.OutboxNotifications.SingleAsync(TestContext!.CancellationToken).ConfigureAwait(false);
            MSTestAssertions.That(() => outbox.Key.Should().Be("outbox-1"));
            outbox.TraceContext = "00-4bf92f3577b34da6a3ce929d0e0e4736-00f067aa0ba902b7-01";
            outbox.DeliveryMode = 1;
            await db.SaveChangesAsync(TestContext!.CancellationToken).ConfigureAwait(false);

            db.DeferredCommands.Add(new DeferredRecord {
                TenantId = string.Empty,
                Key = "deferred-1",
                CommandType = "cmd",
                Payload = "{}",
                TraceContext = "00-4bf92f3577b34da6a3ce929d0e0e4736-00f067aa0ba902b7-01",
                RecurringKey = "recurring-1",
                CronExpression = "* * * * *",
                TimeZoneId = "UTC",
                DueUtc = now,
                StoredAtUtc = now,
                Version = 1,
            });
            await db.SaveChangesAsync(TestContext!.CancellationToken).ConfigureAwait(false);

            var version = await db.SchemaVersions.SingleAsync(TestContext!.CancellationToken).ConfigureAwait(false);
            MSTestAssertions.That(() => version.Version.Should().Be(DurabilitySchema.CurrentVersion));
        }
    }

    private static string ReadBaseline() {
        var assembly = typeof(IdempotencyDbContext).Assembly;
        var name = $"{typeof(IdempotencyDbContext).Namespace}.Schema.0001.baseline.sql";
        var stream = assembly.GetManifestResourceStream(name)
            ?? throw new AssertFailedException($"Missing embedded schema script '{name}'.");
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }

    private sealed class TestFactory(DbContextOptions<IdempotencyDbContext> options) : IDbContextFactory<IdempotencyDbContext> {
        public IdempotencyDbContext CreateDbContext() => new(options);

        public Task<IdempotencyDbContext> CreateDbContextAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(CreateDbContext());
    }
}
