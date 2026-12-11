//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//
namespace Jeninnet.CQRS.Idempotency.EntityFrameworkCore.Tests;

/// <summary>Runs the shared outbox-store conformance suite against the EF Core store.</summary>
[TestClass]
public sealed class EfOutboxStoreConformanceTests : OutboxStoreConformanceTests {
    private string _file = null!;
    private ServiceProvider _provider = null!;
    private ServiceProvider _peerProvider = null!;

    [TestInitialize]
    public void CreateStoresForTest() {
        _file = Path.Combine(Path.GetTempPath(), $"outbox-conformance-{Guid.NewGuid():N}.db");
        _provider = BuildHost(_file);
        _peerProvider = BuildHost(_file);

        using var scope = _provider.CreateScope();
        using var db = scope.ServiceProvider.GetRequiredService<IDbContextFactory<IdempotencyDbContext>>().CreateDbContext();
        db.Database.EnsureCreated();
    }

    [TestCleanup]
    public void Cleanup() {
        _provider.Dispose();
        _peerProvider.Dispose();

        if(File.Exists(_file)) {
            File.Delete(_file);
        }
    }

    /// <inheritdoc />
    protected override IOutboxStore CreateStore() => _provider.GetRequiredService<IOutboxStore>();

    /// <inheritdoc />
    protected override IOutboxStore CreatePeerStore() => _peerProvider.GetRequiredService<IOutboxStore>();

    private static ServiceProvider BuildHost(string file) {
        var services = new ServiceCollection();
        services.AddCqrsEfNotificationOutbox(builder => builder.UseSqlite($"Data Source={file};Pooling=False"));

        return services.BuildServiceProvider();
    }
}
