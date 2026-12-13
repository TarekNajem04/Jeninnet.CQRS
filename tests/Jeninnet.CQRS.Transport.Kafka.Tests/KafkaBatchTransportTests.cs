//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//
namespace Jeninnet.CQRS.Transport.Kafka.Tests;

/// <summary>
/// Kafka batch delivery against a real broker: the shared batch contract plus proof that the
/// consumer coalesces records that are already available.
/// </summary>
[TestClass]
public sealed class KafkaBatchTransportTests : TransportBatchContractTests {
    private static KafkaContainer? _container;
    private static string? _bootstrapServers;
    private static bool _dockerAvailable;
    private static int _transportCounter;

    [ClassInitialize]
    public static async Task ClassInitializeAsync(TestContext testContext) {
        if(!await DockerAvailability.IsAvailableAsync(testContext.CancellationToken).ConfigureAwait(false)) {
            return;
        }

        _container = new KafkaBuilder("confluentinc/cp-kafka:7.5.12").WithKRaft().Build();
        await _container.StartAsync(testContext.CancellationToken).ConfigureAwait(false);
        _bootstrapServers = new Uri(_container.GetBootstrapAddress()).Authority;
        _dockerAvailable = true;
    }

    [ClassCleanup]
    public static async Task ClassCleanupAsync() {
        if(_container is not null) {
            await _container.DisposeAsync().ConfigureAwait(false);
        }
    }

    /// <inheritdoc />
    protected override Task<IMessageTransport> CreateTransportAsync(IMessageSerializer serializer, IMessageTransportHandler handler) {
        RequireDocker();

        var prefix = UniquePrefix();
        var options = new KafkaTransportOptions {
            BootstrapServers = _bootstrapServers ?? throw new InvalidOperationException("The Kafka container is not available."),
            ConsumerGroup = prefix,
            ClientId = "jeninnet-cqrs-kafka-batch-tests",
            NumPartitions = 3,
            HandlerFailureDelay = TimeSpan.FromMilliseconds(50),
        };
        options.Subscriptions.Add(new KafkaSubscription { MessageType = typeof(TransportContractMessage) });

        return Task.FromResult<IMessageTransport>(new KafkaTransport(
            Options.Create(options),
            serializer,
            [handler],
            new TransportNamingConvention(prefix)));
    }

    [TestMethod]
    public async Task Batch_CoalescesAvailableRecordsAsync() {
        RequireDocker();
        var probe = new TransportBatchProbe(new BatchReceiveOptions {
            MaxBatchSize = 5,
            BatchTimeout = TimeSpan.FromSeconds(2),
        });
        var serializer = new JsonMessageSerializer(Options.Create(new JsonMessageSerializerOptions()));
        var transport = await CreateTransportAsync(serializer, new BatchTransportHandler(probe)).ConfigureAwait(false);
        await transport.StartAsync(TestContext!.CancellationToken).ConfigureAwait(false);

        try {
            for(var index = 0; index < 3; index++) {
                await transport.SendAsync(
                    new TransportContractMessage($"coalesce-{index}", index),
                    new TransportMessageOptions {
                        MessageId = $"coalesce-{index}",
                        PartitionKey = "batch-coalesce",
                    },
                    TestContext.CancellationToken).ConfigureAwait(false);
            }

            await SpinUntilAsync(
                () => probe.Received.Count >= 3,
                "coalesced batch delivery",
                TestContext.CancellationToken).ConfigureAwait(false);

            MSTestAssertions.That(() => probe.Batches.Any(static batch => batch.Count >= 2).Should().BeTrue(
                "the Kafka consumer should hand already-available records over in one batch"));
        }
        finally {
            await transport.StopAsync(CancellationToken.None).ConfigureAwait(false);
            await DisposeTransportAsync(transport).ConfigureAwait(false);
        }
    }

    private static string UniquePrefix() =>
        $"cqrs129-{Interlocked.Increment(ref _transportCounter)}-{Guid.NewGuid():N}".ToLowerInvariant();

    private static void RequireDocker() {
        if(!_dockerAvailable || _container is null) {
            MSTestAssertions.That(() => throw new AssertInconclusiveException("Docker is not available; the Kafka batch integration tests were skipped."));
        }
    }

    private static async Task SpinUntilAsync(Func<bool> condition, string what, CancellationToken cancellationToken) {
        var deadline = Environment.TickCount64 + 30_000;

        while(!condition()) {
            if(Environment.TickCount64 > deadline) {
                break;
            }

            await Task.Delay(100, cancellationToken).ConfigureAwait(false);
        }

        MSTestAssertions.That(() => condition().Should().BeTrue($"timed out waiting for: {what}"));
    }
}
