//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//
namespace Jeninnet.CQRS.Idempotency.EntityFrameworkCore.Tests;

/// <summary>
/// Verifies that the durable EF stores persist and restore the encoded W3C trace context for the
/// outbox, deferred delivery, dead letters, and the scheduler.
/// </summary>
[TestClass]
public sealed class EfTraceContextTests {
    public TestContext? TestContext { get; set; }

    [TestMethod]
    public async Task TraceContext_SurvivesOutboxDeferredDeadLetterAndSchedulerPersistenceAsync() {
        // Arrange
        await using var provider = BuildHost();
        var cancellationToken = TestContext!.CancellationToken;
        var now = DateTimeOffset.UtcNow;
        var traceContext = TransportTraceContext.Encode(new Dictionary<string, string>(StringComparer.Ordinal) {
            [TransportHeaders.TraceParent] = "00-11111111111111111111111111111111-2222222222222222-01",
            [TransportHeaders.TraceState] = "vendor=value",
            [TransportHeaders.Baggage] = "note=durable",
        });

        // Act: outbox
        var outbox = provider.GetRequiredService<IOutboxStore>();
        await outbox.StageAsync(
            new OutboxNotification<OutboxTemplate>(new OutboxTemplate("traced"), now) { TraceContext = traceContext },
            cancellationToken).ConfigureAwait(false);
        var outboxRows = await outbox.ListAsync(cancellationToken).ConfigureAwait(false);

        // Act: deferred
        var deferred = provider.GetRequiredService<IDeferredStore>();
        await deferred.StageAsync(
            new DeferredEnvelope<DeferredPing>(new DeferredPing("traced"), now, null) { TraceContext = traceContext },
            cancellationToken).ConfigureAwait(false);
        var deferredRows = await deferred.ListAsync(cancellationToken).ConfigureAwait(false);

        // Act: dead letter
        var deadLetters = provider.GetRequiredService<IDeadLetterStore>();
        var deadLetterKey = await deadLetters.RecordAsync(
            new DeferredEnvelope<DeadLetterPing>(new DeadLetterPing("traced"), now, null) { TraceContext = traceContext },
            new InvalidOperationException("boom"),
            now,
            cancellationToken).ConfigureAwait(false);
        var deadLetter = await deadLetters.GetAsync(deadLetterKey, cancellationToken).ConfigureAwait(false);

        // Act: scheduler captures the ambient activity when the schedule is created.
        var producer = new Activity("schedule-producer").SetIdFormat(ActivityIdFormat.W3C).Start();

        try {
            var scheduler = provider.GetRequiredService<IMessageScheduler>();
            await scheduler.ScheduleAtAsync(
                new ScheduledTestMessage("traced"),
                now.AddMinutes(1),
                cancellationToken: cancellationToken).ConfigureAwait(false);
        }
        finally {
            producer.Stop();
        }

        var schedulerStore = provider.GetRequiredService<ISchedulerStore>();
        var leases = await schedulerStore.LeaseDueAsync(
            "worker",
            10,
            now.AddMinutes(2),
            TimeSpan.FromMinutes(1),
            cancellationToken).ConfigureAwait(false);
        var scheduledTrace = TransportTraceContext.Decode(leases.Single().Message.TraceContext);

        // Assert
        MSTestAssertions.That(() => ((ITraceContextCarrier)outboxRows.Single().Notification).TraceContext.Should().Be(traceContext));
        MSTestAssertions.That(() => ((ITraceContextCarrier)deferredRows.Single().Envelope).TraceContext.Should().Be(traceContext));
        MSTestAssertions.That(() => ((ITraceContextCarrier)deadLetter!.Envelope).TraceContext.Should().Be(traceContext));
        MSTestAssertions.That(() => scheduledTrace.Should().NotBeNull());
        MSTestAssertions.That(() => scheduledTrace![TransportHeaders.TraceParent].Should().Be(producer.Id));

        var restored = TransportTraceContext.Decode(((ITraceContextCarrier)outboxRows.Single().Notification).TraceContext);
        MSTestAssertions.That(() => restored![TransportHeaders.Baggage].Should().Be("note=durable"));
    }

    private static ServiceProvider BuildHost() {
        var file = Path.Combine(Path.GetTempPath(), $"cqrs-trace-{Guid.NewGuid():N}.db");
        var services = new ServiceCollection();
        services.AddCqrsEfDeferredDelivery(builder => builder.UseSqlite($"Data Source={file}"));
        services.AddCqrsEfNotificationOutbox();
        services.AddCqrsEfScheduler();
        var provider = services.BuildServiceProvider();

        using(var scope = provider.CreateScope()) {
            var db = scope.ServiceProvider.GetRequiredService<IDbContextFactory<IdempotencyDbContext>>().CreateDbContext();
            db.Database.EnsureCreated();
        }

        return provider;
    }

    private sealed record OutboxTemplate(string Name) : INotification;

    private sealed record DeferredPing(string Value) : ICommand;

    private sealed record DeadLetterPing(string Value) : ICommand;
}
