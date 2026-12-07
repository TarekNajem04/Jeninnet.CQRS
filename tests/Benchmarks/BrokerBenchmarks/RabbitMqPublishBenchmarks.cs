//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//
namespace Jeninnet.CQRS.Benchmarks.Broker;

/// <summary>
/// RabbitMQ publish path: one fan-out publish with publisher confirms and a local no-op consumer.
/// The benchmark measures the broker round trip plus envelope serialization, not consumer business
/// logic. It is intentionally outside the default suite because it needs a live broker.
/// </summary>
[MemoryDiagnoser]
public class RabbitMqPublishBenchmarks : IAsyncDisposable {
    private readonly Ping _message = new("bench");
    private RabbitMqTransport _transport = null!;

    [BenchmarkCancellation]
    public CancellationToken CancellationToken { get; set; }

    [GlobalSetup]
    public void Setup() {
        var options = new RabbitMqTransportOptions {
            HostName = BrokerEnvironment.Host,
            Port = BrokerEnvironment.Port,
            UserName = BrokerEnvironment.UserName,
            Password = BrokerEnvironment.Password,
            VirtualHost = BrokerEnvironment.VirtualHost,
            ClientProvidedName = "jeninnet-cqrs-benchmarks",
            EnableDeadLetter = false,
        };
        options.Subscriptions.Add(new RabbitMqSubscription {
            MessageType = typeof(Ping),
            QueueName = "jeninnet-cqrs-benchmarks",
        });

        _transport = new RabbitMqTransport(
            Options.Create(options),
            new JsonMessageSerializer(Options.Create(new JsonMessageSerializerOptions())),
            [new NoopHandler()],
            new TransportNamingConvention());
        _transport.StartAsync().GetAwaiter().GetResult();
    }

    [Benchmark]
    public Task Publish() => _transport.PublishAsync(_message);

    [GlobalCleanup]
    public void Cleanup() => DisposeAsync().AsTask().GetAwaiter().GetResult();

    public async ValueTask DisposeAsync() {
        if(_transport is not null) {
            await _transport.DisposeAsync().ConfigureAwait(false);
        }

        GC.SuppressFinalize(this);
    }

    public sealed record Ping(string Name);

    private sealed class NoopHandler : IMessageTransportHandler {
        public Task HandleAsync(TransportEnvelope envelope, CancellationToken cancellationToken = default) =>
            Task.CompletedTask;
    }
}
