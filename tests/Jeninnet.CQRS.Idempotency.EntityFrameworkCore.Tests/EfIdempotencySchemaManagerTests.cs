//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//
namespace Jeninnet.CQRS.Idempotency.EntityFrameworkCore.Tests;

[TestClass]
public sealed class EfIdempotencySchemaManagerTests {
    public TestContext? TestContext { get; set; }

    [TestMethod]
    public async Task MigrateAsync_StampsExistingDatabase_PreservesData() {
        // Arrange: simulate a pre-versioned database created from the current model.
        var file = NewDbFile();
        var options = new DbContextOptionsBuilder<IdempotencyDbContext>().UseSqlite($"Data Source={file}").Options;
        var factory = new TestFactory(options);

        await using(var db = await factory.CreateDbContextAsync(TestContext!.CancellationToken).ConfigureAwait(false)) {
            await db.Database.EnsureCreatedAsync(TestContext!.CancellationToken).ConfigureAwait(false);
            db.Inbox.Add(new InboxRecord {
                TenantId = string.Empty,
                MessageId = "msg-1",
                ReceivedAtUtc = DateTimeOffset.UtcNow,
                ProcessedAtUtc = DateTimeOffset.UtcNow,
                Version = 1
            });
            await db.SaveChangesAsync(TestContext!.CancellationToken).ConfigureAwait(false);
        }

        var manager = new IdempotencySchemaManager(factory);

        // Act
        await manager.MigrateAsync(new DurabilitySchemaOptions { StampCurrentVersionWhenMissing = true }, TestContext!.CancellationToken).ConfigureAwait(false);

        // Assert
        await using var verify = await factory.CreateDbContextAsync(TestContext!.CancellationToken).ConfigureAwait(false);
        var inbox = await verify.Inbox.SingleAsync(TestContext!.CancellationToken).ConfigureAwait(false);
        Assert.AreEqual("msg-1", inbox.MessageId);
        var version = await verify.SchemaVersions.SingleAsync(TestContext!.CancellationToken).ConfigureAwait(false);
        Assert.AreEqual(DurabilitySchema.Component, version.Component);
        Assert.AreEqual(DurabilitySchema.CurrentVersion, version.Version);
    }

    [TestMethod]
    public async Task ValidateAsync_MissingVersion_ThrowsClearMessage() {
        // Arrange
        var file = NewDbFile();
        var options = new DbContextOptionsBuilder<IdempotencyDbContext>().UseSqlite($"Data Source={file}").Options;
        var factory = new TestFactory(options);
        await using(var db = await factory.CreateDbContextAsync(TestContext!.CancellationToken).ConfigureAwait(false)) {
            await db.Database.EnsureCreatedAsync(TestContext!.CancellationToken).ConfigureAwait(false);
        }

        var manager = new IdempotencySchemaManager(factory);

        // Act / Assert
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(
            () => manager.ValidateAsync(TestContext!.CancellationToken)).ConfigureAwait(false);
        Assert.Contains("no schema version row", ex.Message);
        Assert.Contains("MigrateAsync", ex.Message);
    }

    [TestMethod]
    public async Task ValidateAsync_NewerVersion_ThrowsClearMessage() {
        // Arrange
        var file = NewDbFile();
        var options = new DbContextOptionsBuilder<IdempotencyDbContext>().UseSqlite($"Data Source={file}").Options;
        var factory = new TestFactory(options);
        var manager = new IdempotencySchemaManager(factory);
        await manager.MigrateAsync(cancellationToken: TestContext!.CancellationToken).ConfigureAwait(false);

        await using(var db = await factory.CreateDbContextAsync(TestContext!.CancellationToken).ConfigureAwait(false)) {
            var row = await db.SchemaVersions.SingleAsync(TestContext!.CancellationToken).ConfigureAwait(false);
            row.Version = DurabilitySchema.CurrentVersion + 99;
            await db.SaveChangesAsync(TestContext!.CancellationToken).ConfigureAwait(false);
        }

        // Act / Assert
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(
            () => manager.ValidateAsync(TestContext!.CancellationToken)).ConfigureAwait(false);
        Assert.Contains("newer than this package supports", ex.Message);
    }

    [TestMethod]
    public async Task StartupValidation_Enabled_FailsOnMissingVersion() {
        // Arrange
        var file = NewDbFile();
        var options = new DbContextOptionsBuilder<IdempotencyDbContext>().UseSqlite($"Data Source={file}").Options;
        await using(var db = new IdempotencyDbContext(options)) {
            await db.Database.EnsureCreatedAsync(TestContext!.CancellationToken).ConfigureAwait(false);
        }

        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton<IDbContextFactory<IdempotencyDbContext>>(new TestFactory(options));
        services.AddCqrsEfDurabilitySchema(o => o.ValidateSchemaOnStartup = true);
        await using var provider = services.BuildServiceProvider();
        var hosted = provider.GetServices<IHostedService>().OfType<Microsoft.Extensions.Hosting.IHostedService>().Single();

        // Act / Assert
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(
            () => hosted.StartAsync(TestContext!.CancellationToken)).ConfigureAwait(false);
        Assert.Contains("no schema version row", ex.Message);
    }

    [TestMethod]
    public async Task MigrateAsync_FreshDatabase_CreatesSchemaAndStampsVersion() {
        // Arrange
        var file = NewDbFile();
        var options = new DbContextOptionsBuilder<IdempotencyDbContext>().UseSqlite($"Data Source={file}").Options;
        var factory = new TestFactory(options);
        var manager = new IdempotencySchemaManager(factory);

        // Act
        await manager.MigrateAsync(cancellationToken: TestContext!.CancellationToken).ConfigureAwait(false);

        // Assert
        await using var verify = await factory.CreateDbContextAsync(TestContext!.CancellationToken).ConfigureAwait(false);
        var version = await verify.SchemaVersions.SingleAsync(TestContext!.CancellationToken).ConfigureAwait(false);
        Assert.AreEqual(DurabilitySchema.CurrentVersion, version.Version);
        Assert.AreEqual(0, await verify.Inbox.CountAsync(TestContext!.CancellationToken).ConfigureAwait(false));
    }

    [TestMethod]
    public async Task MigrateAsync_Preview2StyleUnversionedDatabase_PreservesData() {
        // Arrange: pre-versioning database (tables/data exist, no schema version row).
        var file = NewDbFile();
        var options = new DbContextOptionsBuilder<IdempotencyDbContext>().UseSqlite($"Data Source={file}").Options;
        var factory = new TestFactory(options);
        var now = DateTimeOffset.UtcNow;

        await using(var db = await factory.CreateDbContextAsync(TestContext!.CancellationToken).ConfigureAwait(false)) {
            await db.Database.EnsureCreatedAsync(TestContext!.CancellationToken).ConfigureAwait(false);
            db.Inbox.Add(new InboxRecord { TenantId = string.Empty, MessageId = "msg-1", ReceivedAtUtc = now, ProcessedAtUtc = now, Version = 1 });
            db.OutboxNotifications.Add(new OutboxRecord { TenantId = string.Empty, Key = "outbox-1", NotificationType = "t", Payload = "{}", StagedAtUtc = now, Version = 1 });
            await db.SaveChangesAsync(TestContext!.CancellationToken).ConfigureAwait(false);
            var rows = await db.SchemaVersions.ToListAsync(TestContext!.CancellationToken).ConfigureAwait(false);
            db.SchemaVersions.RemoveRange(rows);
            await db.SaveChangesAsync(TestContext!.CancellationToken).ConfigureAwait(false);
        }

        var manager = new IdempotencySchemaManager(factory);

        // Act
        await manager.MigrateAsync(new DurabilitySchemaOptions { StampCurrentVersionWhenMissing = true }, TestContext!.CancellationToken).ConfigureAwait(false);

        // Assert - no data loss and schema is stamped.
        await using var verify = await factory.CreateDbContextAsync(TestContext!.CancellationToken).ConfigureAwait(false);
        Assert.AreEqual("msg-1", (await verify.Inbox.SingleAsync(TestContext!.CancellationToken).ConfigureAwait(false)).MessageId);
        Assert.AreEqual("outbox-1", (await verify.OutboxNotifications.SingleAsync(TestContext!.CancellationToken).ConfigureAwait(false)).Key);
        var version = await verify.SchemaVersions.SingleAsync(TestContext!.CancellationToken).ConfigureAwait(false);
        Assert.AreEqual(DurabilitySchema.CurrentVersion, version.Version);
    }

    private static string NewDbFile() {
        var file = Path.Combine(Path.GetTempPath(), "jeninnet-cqrs-idem-schema-" + Guid.NewGuid().ToString("N") + ".db");
        return file;
    }

    private sealed class TestFactory(DbContextOptions<IdempotencyDbContext> options) : IDbContextFactory<IdempotencyDbContext> {
        public IdempotencyDbContext CreateDbContext() => new(options);
        public Task<IdempotencyDbContext> CreateDbContextAsync(CancellationToken cancellationToken = default) => Task.FromResult(CreateDbContext());
    }
}
