//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//
namespace Jeninnet.CQRS.Sagas.EntityFrameworkCore.Tests;

/// <summary>
/// Runs the shipped SQL Server scripts against a real server. These tests are opt-in through
/// <c>CQRS_SQLSERVER_CONNECTION</c>; the default test run skips them.
/// </summary>
[TestClass]
public sealed class EfSagaSqlServerSchemaTests {
    public TestContext? TestContext { get; set; }

    [TestMethod]
    public async Task BaselineScript_CreatesSchemaThatValidatesAndStoresRows() {
        if(!SqlServerSchemaTestDatabase.IsAvailable) {
            MSTestAssertions.That(() => throw new AssertInconclusiveException("Set CQRS_SQLSERVER_CONNECTION to run the SQL Server schema tests."));
            return;
        }

        await using var database = await SqlServerSchemaTestDatabase.CreateAsync(TestContext!.CancellationToken).ConfigureAwait(false);
        var options = new DbContextOptionsBuilder<SagaDbContext>()
            .UseSqlServer(database.ConnectionString)
            .Options;
        var factory = new TestFactory(options);
        var now = DateTimeOffset.UtcNow;

        await using(var db = await factory.CreateDbContextAsync(TestContext!.CancellationToken).ConfigureAwait(false)) {
            await SqlServerSchemaTestDatabase.ExecuteScriptAsync(db, ReadBaseline(), TestContext!.CancellationToken).ConfigureAwait(false);
        }

        // The baseline stamps version 1 itself, so validation must pass without a migration.
        await new SagaSchemaManager(factory).ValidateAsync(TestContext!.CancellationToken).ConfigureAwait(false);

        await using(var db = await factory.CreateDbContextAsync(TestContext!.CancellationToken).ConfigureAwait(false)) {
            db.Sagas.Add(new SagaRecordEntity {
                TenantId = string.Empty,
                SagaId = "baseline-1",
                StateType = typeof(int).AssemblyQualifiedName!,
                State = [1, 2, 3],
                CurrentState = "Started",
                Progress = "{}",
                Version = 1,
                CreatedAtUtc = now,
                UpdatedAtUtc = now,
            });
            await db.SaveChangesAsync(TestContext!.CancellationToken).ConfigureAwait(false);
            await MSTestAssertions.ThatAsync(async () => (await db.Sagas.CountAsync(TestContext!.CancellationToken).ConfigureAwait(false)).Should().Be(1)).ConfigureAwait(false);
        }
    }

    [TestMethod]
    public async Task Preview2ShapedDatabase_UpgradesInPlaceAndPreservesData() {
        if(!SqlServerSchemaTestDatabase.IsAvailable) {
            MSTestAssertions.That(() => throw new AssertInconclusiveException("Set CQRS_SQLSERVER_CONNECTION to run the SQL Server schema tests."));
            return;
        }

        await using var database = await SqlServerSchemaTestDatabase.CreateAsync(TestContext!.CancellationToken).ConfigureAwait(false);
        var options = new DbContextOptionsBuilder<SagaDbContext>()
            .UseSqlServer(database.ConnectionString)
            .Options;
        var factory = new TestFactory(options);
        var now = DateTimeOffset.UtcNow;
        var stateType = typeof(int).AssemblyQualifiedName!;

        await using(var db = await factory.CreateDbContextAsync(TestContext!.CancellationToken).ConfigureAwait(false)) {
            await db.Database.EnsureCreatedAsync(TestContext!.CancellationToken).ConfigureAwait(false);
            db.Sagas.Add(new SagaRecordEntity {
                TenantId = "tenant-a",
                SagaId = "order-1",
                StateType = stateType,
                State = [9, 8, 7],
                CurrentState = "Pending",
                Progress = "{}",
                Version = 2,
                CreatedAtUtc = now,
                UpdatedAtUtc = now,
            });
            db.SagaEffects.Add(new SagaEffectRecord {
                TenantId = "tenant-a",
                Key = "effect-1",
                SagaId = "order-1",
                StateType = stateType,
                Kind = 0,
                MessageType = "cmd",
                Payload = [1, 2],
                DueUtc = now.UtcDateTime,
                NextAttemptUtc = now.UtcDateTime,
                CreatedAtUtc = now.UtcDateTime,
                Version = 1,
            });
            await db.SaveChangesAsync(TestContext!.CancellationToken).ConfigureAwait(false);

            // No version row: the database predates versioning.
            await db.Database.ExecuteSqlRawAsync("DELETE FROM [dbo].[__CqrsSchemaVersions];", TestContext!.CancellationToken).ConfigureAwait(false);
        }

        // Act: the tenant-key upgrade script runs against the current shape (idempotent) and stamps.
        await new SagaSchemaManager(factory)
            .MigrateAsync(new DurabilitySchemaOptions { StampCurrentVersionWhenMissing = true }, TestContext!.CancellationToken)
            .ConfigureAwait(false);

        // Assert: saga and effect rows survive with their tenant, and the version is stamped.
        await using(var db = await factory.CreateDbContextAsync(TestContext!.CancellationToken).ConfigureAwait(false)) {
            var saga = await db.Sagas.SingleAsync(TestContext!.CancellationToken).ConfigureAwait(false);
            MSTestAssertions.That(() => saga.TenantId.Should().Be("tenant-a"));
            MSTestAssertions.That(() => saga.SagaId.Should().Be("order-1"));
            MSTestAssertions.That(() => new byte[] { 9, 8, 7 }.SequenceEqual(saga.State).Should().BeTrue());

            var effect = await db.SagaEffects.SingleAsync(TestContext!.CancellationToken).ConfigureAwait(false);
            MSTestAssertions.That(() => effect.Key.Should().Be("effect-1"));

            var version = await db.SchemaVersions.SingleAsync(TestContext!.CancellationToken).ConfigureAwait(false);
            MSTestAssertions.That(() => version.Version.Should().Be(DurabilitySchema.CurrentVersion));

            // The upgrade script must not break writes after it ran.
            db.SagaTimeline.Add(new SagaTimelineRecordEntity {
                TenantId = "tenant-a",
                StateType = stateType,
                SagaId = "order-1",
                TimestampUtc = now,
                Kind = SagaTimelineKind.Transition,
                ToState = "Pending",
            });
            await db.SaveChangesAsync(TestContext!.CancellationToken).ConfigureAwait(false);
        }
    }

    private static string ReadBaseline() {
        var assembly = typeof(SagaDbContext).Assembly;
        var name = $"{typeof(SagaDbContext).Namespace}.Schema.0001.baseline.sql";
        var stream = assembly.GetManifestResourceStream(name)
            ?? throw new AssertFailedException($"Missing embedded schema script '{name}'.");
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }

    private sealed class TestFactory(DbContextOptions<SagaDbContext> options) : IDbContextFactory<SagaDbContext> {
        public SagaDbContext CreateDbContext() => new(options);

        public Task<SagaDbContext> CreateDbContextAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(CreateDbContext());
    }
}
