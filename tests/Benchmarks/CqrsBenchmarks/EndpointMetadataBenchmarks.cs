//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//
namespace Jeninnet.CQRS.Benchmarks;

/// <summary>
/// Endpoint metadata resolution: the per-message lookup used by transports versus the named lookup
/// used by operators and filters. Both read the validated, immutable registry created at startup.
/// </summary>
[MemoryDiagnoser]
[BenchmarkCategory("FastDurability")]
public class EndpointMetadataBenchmarks {
    private ServiceProvider _provider = null!;
    private EndpointConfigurationRegistry _registry = null!;

    [GlobalSetup]
    public void Setup() {
        var services = new ServiceCollection();
        services.ConfigureEndpoint<Ping>(static builder => builder.Named("ping"));
        services.ConfigureEndpoint<Pong>(static builder => builder
            .Named("pong")
            .WithRetry(2, TimeSpan.FromMilliseconds(10)));

        _provider = services.BuildServiceProvider();
        _registry = _provider.GetRequiredService<EndpointConfigurationRegistry>();
    }

    [GlobalCleanup]
    public void Cleanup() => _provider.Dispose();

    [Benchmark(Baseline = true)]
    public EndpointConfiguration? FindConfigured() => _registry.Find(typeof(Ping));

    [Benchmark]
    public EndpointConfiguration GetRequiredByName() => _registry.GetRequired("ping");

    public sealed record Ping(string Name) : ICommand;
    public sealed record Pong(string Name) : INotification;
}
