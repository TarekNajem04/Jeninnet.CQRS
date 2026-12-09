//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//
namespace Jeninnet.CQRS.Sagas.EntityFrameworkCore.Tests;

[TestClass]
public sealed class EfSagaSchemaManagerTests {
    public TestContext? TestContext { get; set; }

    [TestMethod]
    public async Task MigrateAsync_StampsExistingDatabase_PreservesData() {
        // Arrange: simulate a pre-versioned database created from the current model.
        var file = NewDbFile();
        var options = new DbContextOptionsBuilder<SagaDbContext>().UseSqlite($"Data Source={file}").Options;
        var factory = new TestFactory(options);

        await using(var db = await factory.CreateDbContextAsync(TestContext!.CancellationToken).ConfigureAwait(false)) {
            await db.Database.EnsureCreatedAsync(TestContext!.CancellationToken).ConfigureAwait(false);
            db.Sagas.Add(new SagaRecordEntity {
                TenantId = string.Empty,
                SagaId = "saga-1",
                StateType = typeof(int).AssemblyQualifiedName!,
                State = [1, 2, 3],
                CurrentState = "Started",
                Progress = "{}",
                Version = 1,
                CreatedAtUtc = DateTimeOffset.UtcNow,
                UpdatedAtUtc = DateTimeOffset.UtcNow
            });
            await db.SaveChangesAsync(TestContext!.CancellationToken).ConfigureAwait(false);
        }

        var manager = new SagaSchemaManager(factory);

        // Act
        await manager.MigrateAsync(new DurabilitySchemaOptions { StampCurrentVersionWhenMissing = true }, TestContext!.CancellationToken).ConfigureAwait(false);

        // Assert - data preserved and version stamped.
        await using var verify = await factory.CreateDbContextAsync(TestContext!.CancellationToken).ConfigureAwait(false);
        var saga = await verify.Sagas.SingleAsync(TestContext!.CancellationToken).ConfigureAwait(false);
        MSTestAssertions.That(() => saga.SagaId.Should().Be("saga-1"));
        var version = await verify.SchemaVersions.SingleAsync(TestContext!.CancellationToken).ConfigureAwait(false);
        MSTestAssertions.That(() => version.Component.Should().Be(DurabilitySchema.Component));
        MSTestAssertions.That(() => version.Version.Should().Be(DurabilitySchema.CurrentVersion));
    }

    [TestMethod]
    public async Task ValidateAsync_MissingVersion_ThrowsClearMessage() {
        // Arrange
        var file = NewDbFile();
        var options = new DbContextOptionsBuilder<SagaDbContext>().UseSqlite($"Data Source={file}").Options;
        var factory = new TestFactory(options);
        await using(var db = await factory.CreateDbContextAsync(TestContext!.CancellationToken).ConfigureAwait(false)) {
            await db.Database.EnsureCreatedAsync(TestContext!.CancellationToken).ConfigureAwait(false);
        }

        var manager = new SagaSchemaManager(factory);

        // Act / Assert
        var ex = (await FluentActions.Awaiting(() => manager.ValidateAsync(TestContext!.CancellationToken))
            .Should()
            .ThrowAsync<InvalidOperationException>()
            .ConfigureAwait(false)).Which;
        MSTestAssertions.That(() => ex.Message.Should().Contain("no schema version row"));
        MSTestAssertions.That(() => ex.Message.Should().Contain("MigrateAsync"));
    }

    [TestMethod]
    public async Task ValidateAsync_NewerVersion_ThrowsClearMessage() {
        // Arrange
        var file = NewDbFile();
        var options = new DbContextOptionsBuilder<SagaDbContext>().UseSqlite($"Data Source={file}").Options;
        var factory = new TestFactory(options);
        var manager = new SagaSchemaManager(factory);
        await manager.MigrateAsync(cancellationToken: TestContext!.CancellationToken).ConfigureAwait(false);

        await using(var db = await factory.CreateDbContextAsync(TestContext!.CancellationToken).ConfigureAwait(false)) {
            var row = await db.SchemaVersions.SingleAsync(TestContext!.CancellationToken).ConfigureAwait(false);
            row.Version = DurabilitySchema.CurrentVersion + 99;
            await db.SaveChangesAsync(TestContext!.CancellationToken).ConfigureAwait(false);
        }

        // Act / Assert
        var ex = (await FluentActions.Awaiting(() => manager.ValidateAsync(TestContext!.CancellationToken))
            .Should()
            .ThrowAsync<InvalidOperationException>()
            .ConfigureAwait(false)).Which;
        MSTestAssertions.That(() => ex.Message.Should().Contain("newer than this package supports"));
    }

    [TestMethod]
    public async Task StartupValidation_Enabled_FailsOnMissingVersion() {
        // Arrange
        var file = NewDbFile();
        var options = new DbContextOptionsBuilder<SagaDbContext>().UseSqlite($"Data Source={file}").Options;
        await using(var db = new SagaDbContext(options)) {
            await db.Database.EnsureCreatedAsync(TestContext!.CancellationToken).ConfigureAwait(false);
        }

        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton<IDbContextFactory<SagaDbContext>>(new TestFactory(options));
        services.AddCqrsEfSagaSchema(o => o.ValidateSchemaOnStartup = true);
        await using var provider = services.BuildServiceProvider();
        var hosted = provider.GetServices<IHostedService>().OfType<Microsoft.Extensions.Hosting.IHostedService>().Single();

        // Act / Assert
        var ex = (await FluentActions.Awaiting(() => hosted.StartAsync(TestContext!.CancellationToken))
            .Should()
            .ThrowAsync<InvalidOperationException>()
            .ConfigureAwait(false)).Which;
        MSTestAssertions.That(() => ex.Message.Should().Contain("no schema version row"));
    }

    [TestMethod]
    public async Task MigrateAsync_FreshDatabase_CreatesSchemaAndStampsVersion() {
        // Arrange
        var file = NewDbFile();
        var options = new DbContextOptionsBuilder<SagaDbContext>().UseSqlite($"Data Source={file}").Options;
        var factory = new TestFactory(options);
        var manager = new SagaSchemaManager(factory);

        // Act
        await manager.MigrateAsync(cancellationToken: TestContext!.CancellationToken).ConfigureAwait(false);

        // Assert
        await using var verify = await factory.CreateDbContextAsync(TestContext!.CancellationToken).ConfigureAwait(false);
        var version = await verify.SchemaVersions.SingleAsync(TestContext!.CancellationToken).ConfigureAwait(false);
        MSTestAssertions.That(() => version.Version.Should().Be(DurabilitySchema.CurrentVersion));
        await MSTestAssertions.ThatAsync(async () => (await verify.Sagas.CountAsync(TestContext!.CancellationToken).ConfigureAwait(false)).Should().Be(0)).ConfigureAwait(false);
    }

    [TestMethod]
    public async Task MigrateAsync_Preview2StyleUnversionedDatabase_PreservesSagaData() {
        // Arrange: a pre-CQRS-155 database has domain tables/data but no __CqrsSchemaVersions row.
        var file = NewDbFile();
        var options = new DbContextOptionsBuilder<SagaDbContext>().UseSqlite($"Data Source={file}").Options;
        var factory = new TestFactory(options);
        var now = DateTimeOffset.UtcNow;

        await using(var db = await factory.CreateDbContextAsync(TestContext!.CancellationToken).ConfigureAwait(false)) {
            await db.Database.EnsureCreatedAsync(TestContext!.CancellationToken).ConfigureAwait(false);
            db.Sagas.Add(new SagaRecordEntity {
                TenantId = "tenant-a",
                SagaId = "order-1",
                StateType = typeof(int).AssemblyQualifiedName!,
                State = [9, 8, 7],
                CurrentState = "Pending",
                Progress = "{}",
                Version = 2,
                CreatedAtUtc = now,
                UpdatedAtUtc = now
            });
            db.SagaEffects.Add(new SagaEffectRecord {
                TenantId = "tenant-a",
                Key = "effect-1",
                SagaId = "order-1",
                StateType = typeof(int).AssemblyQualifiedName!,
                Kind = 0,
                MessageType = "cmd",
                Payload = [1, 2],
                DueUtc = now.UtcDateTime,
                NextAttemptUtc = now.UtcDateTime,
                CreatedAtUtc = now.UtcDateTime,
                Version = 1
            });
            await db.SaveChangesAsync(TestContext!.CancellationToken).ConfigureAwait(false);

            // Simulate preview.2: drop the version row/table presence by removing the row.
            var rows = await db.SchemaVersions.ToListAsync(TestContext!.CancellationToken).ConfigureAwait(false);
            db.SchemaVersions.RemoveRange(rows);
            await db.SaveChangesAsync(TestContext!.CancellationToken).ConfigureAwait(false);
        }

        var manager = new SagaSchemaManager(factory);

        // Act
        await manager.MigrateAsync(new DurabilitySchemaOptions { StampCurrentVersionWhenMissing = true }, TestContext!.CancellationToken).ConfigureAwait(false);

        // Assert - no data loss and schema is stamped.
        await using var verify = await factory.CreateDbContextAsync(TestContext!.CancellationToken).ConfigureAwait(false);
        var saga = await verify.Sagas.SingleAsync(TestContext!.CancellationToken).ConfigureAwait(false);
        MSTestAssertions.That(() => saga.TenantId.Should().Be("tenant-a"));
        MSTestAssertions.That(() => saga.SagaId.Should().Be("order-1"));
        MSTestAssertions.That(() => new byte[] { 9, 8, 7 }.SequenceEqual(saga.State).Should().BeTrue());
        var effect = await verify.SagaEffects.SingleAsync(TestContext!.CancellationToken).ConfigureAwait(false);
        MSTestAssertions.That(() => effect.Key.Should().Be("effect-1"));
        var version = await verify.SchemaVersions.SingleAsync(TestContext!.CancellationToken).ConfigureAwait(false);
        MSTestAssertions.That(() => version.Version.Should().Be(DurabilitySchema.CurrentVersion));
    }

    private static string NewDbFile() {
        var file = Path.Combine(Path.GetTempPath(), "jeninnet-cqrs-saga-schema-" + Guid.NewGuid().ToString("N") + ".db");
        return file;
    }

    private sealed class TestFactory(DbContextOptions<SagaDbContext> options) : IDbContextFactory<SagaDbContext> {
        public SagaDbContext CreateDbContext() => new(options);
        public Task<SagaDbContext> CreateDbContextAsync(CancellationToken cancellationToken = default) => Task.FromResult(CreateDbContext());
    }
}
