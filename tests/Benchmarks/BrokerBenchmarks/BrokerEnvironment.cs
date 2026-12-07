//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//
using System.Net.Sockets;

namespace Jeninnet.CQRS.Benchmarks.Broker;

/// <summary>
/// Reads the broker benchmark environment once. These variables are intentionally not part of the
/// normal test or benchmark run: a broker is never started implicitly.
/// </summary>
internal static class BrokerEnvironment {
    internal static bool IsEnabled {
        get {
            var value = Environment.GetEnvironmentVariable("CQRS_BENCHMARK_RABBITMQ");

            return string.Equals(value, "1", StringComparison.OrdinalIgnoreCase) ||
                (bool.TryParse(value, out var enabled) && enabled);
        }
    }

    internal static string Host => Value("CQRS_BENCHMARK_RABBITMQ_HOST", "localhost");
    internal static int Port => int.TryParse(Environment.GetEnvironmentVariable("CQRS_BENCHMARK_RABBITMQ_PORT"), out var port)
        ? port
        : 5672;
    internal static string UserName => Value("CQRS_BENCHMARK_RABBITMQ_USER", "guest");
    internal static string Password => Value("CQRS_BENCHMARK_RABBITMQ_PASSWORD", "guest");
    internal static string VirtualHost => Value("CQRS_BENCHMARK_RABBITMQ_VHOST", "/");

    internal static bool IsReachable() {
        try {
            using var client = new TcpClient();
            var connect = client.ConnectAsync(Host, Port);

            return connect.Wait(TimeSpan.FromSeconds(3)) && client.Connected;
        }
        catch(Exception exception) when(exception is SocketException or AggregateException or TimeoutException) {
            return false;
        }
    }

    private static string Value(string name, string fallback) {
        var value = Environment.GetEnvironmentVariable(name);

        return string.IsNullOrWhiteSpace(value) ? fallback : value;
    }
}
