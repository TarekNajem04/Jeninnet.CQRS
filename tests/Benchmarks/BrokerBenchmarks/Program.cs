//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//
namespace Jeninnet.CQRS.Benchmarks.Broker;

/// <summary>
/// Runs the RabbitMQ publish benchmark only when the operator explicitly enables it and the broker
/// endpoint accepts a TCP connection. A missing broker is a clean skip, not a failed benchmark.
/// </summary>
public static class Program {
    public static int Main() {
        if(!BrokerEnvironment.IsEnabled) {
            Console.WriteLine(
                "RabbitMQ benchmark skipped. Set CQRS_BENCHMARK_RABBITMQ=1 and optionally " +
                "CQRS_BENCHMARK_RABBITMQ_HOST/PORT/USER/PASSWORD/VHOST, then run again.");

            return 0;
        }

        if(!BrokerEnvironment.IsReachable()) {
            Console.WriteLine(
                $"RabbitMQ benchmark skipped: {BrokerEnvironment.Host}:{BrokerEnvironment.Port} is not reachable.");

            return 0;
        }

        _ = BenchmarkRunner.Run<RabbitMqPublishBenchmarks>();

        return 0;
    }
}
