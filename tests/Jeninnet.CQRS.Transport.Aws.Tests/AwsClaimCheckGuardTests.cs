//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//
namespace Jeninnet.CQRS.Transport.Aws.Tests;

/// <summary>
/// Guards the AWS claim-check boundary: a real deployment must not stage oversize payloads in
/// producer-local memory, and a consumer host must resolve a staged payload from the durable store.
/// </summary>
[TestClass]
public sealed class AwsClaimCheckGuardTests {
    public TestContext? TestContext { get; set; }

    [TestMethod]
    public async Task Startup_FailsWhenTheClaimCheckStoreIsInMemory() {
        // Arrange
        var services = new ServiceCollection();
        services.AddCqrsAws(static options => options.Subscriptions.Add(new AwsSubscription {
            MessageType = typeof(TransportContractMessage),
        }));
        await using var provider = services.BuildServiceProvider();

        // Act: the guard is the first hosted service and runs before the transport starts.
        var guard = ActivatorUtilities.CreateInstance<AwsDurableClaimCheckGuard>(provider);
        var exception = (await FluentActions.Awaiting(() => guard.StartAsync(TestContext!.CancellationToken))
            .Should()
            .ThrowAsync<InvalidOperationException>()
            .ConfigureAwait(false)).Which;

        // Assert
        MSTestAssertions.That(() => exception.Message.Should().Contain("durable IClaimCheckStore"));
    }

    [TestMethod]
    public async Task Startup_AllowsTheInMemoryStoreOnlyWhenExplicitlyEnabledForTests() {
        // Arrange
        var services = new ServiceCollection();
        services.AddCqrsAws(static options => {
            options.AllowInMemoryClaimCheck = true;
            options.Subscriptions.Add(new AwsSubscription { MessageType = typeof(TransportContractMessage) });
        });
        await using var provider = services.BuildServiceProvider();

        // Act
        var guard = ActivatorUtilities.CreateInstance<AwsDurableClaimCheckGuard>(provider);

        // Assert
        await guard.StartAsync(TestContext!.CancellationToken).ConfigureAwait(false);
    }

    [TestMethod]
    public async Task Startup_AcceptsADurableFileSystemStore() {
        // Arrange
        var root = NewClaimCheckDirectory();
        var services = new ServiceCollection();
        services.AddCqrsFileSystemClaimCheck(options => options.RootPath = root);
        services.AddCqrsAws(static options => options.Subscriptions.Add(new AwsSubscription {
            MessageType = typeof(TransportContractMessage),
        }));
        await using var provider = services.BuildServiceProvider();

        // Act
        var guard = ActivatorUtilities.CreateInstance<AwsDurableClaimCheckGuard>(provider);

        // Assert
        await guard.StartAsync(TestContext!.CancellationToken).ConfigureAwait(false);
    }

    [TestMethod]
    public async Task StagedPayload_IsResolvedByAnIndependentConsumerHost() {
        // Arrange: two independent stores over the same directory model the producer and consumer
        // processes; nothing is shared in memory.
        var root = NewClaimCheckDirectory();
        var payload = new byte[300_000];
        Random.Shared.NextBytes(payload);
        const string ContentType = "application/json";
        var options = Options.Create(new ClaimCheckOptions { ThresholdBytes = 1024 });

        var producer = new ClaimCheckPolicy(options, [new FileSystemClaimCheckStore(root)]);
        var consumer = new ClaimCheckPolicy(options, [new FileSystemClaimCheckStore(root)]);

        // Act
        var key = await producer.StageIfLargeAsync(payload, ContentType, TestContext!.CancellationToken).ConfigureAwait(false);
        var resolved = await consumer.GetClaimAsync(key, ContentType, TestContext!.CancellationToken).ConfigureAwait(false);

        // Assert
        MSTestAssertions.That(() => key.Should().NotBeNull());
        MSTestAssertions.That(() => resolved.Should().NotBeNull());
        MSTestAssertions.That(() => payload.AsSpan().SequenceEqual(resolved).Should().BeTrue());
    }

    private static string NewClaimCheckDirectory() {
        var root = Path.Combine(Path.GetTempPath(), "jeninnet-aws-claim-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);

        return root;
    }
}
