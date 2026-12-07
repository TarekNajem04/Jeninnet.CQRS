# BrokerBenchmarks

`BrokerBenchmarks` measures the RabbitMQ transport publish path with a live broker. It is a
separate executable because a broker-dependent benchmark must never fail the normal test or
benchmark run when no broker is available.

## What it measures

- One fan-out publish with publisher confirms.
- Envelope serialization and RabbitMQ publish/confirm round trip.
- A local no-op consumer acknowledges the delivery; business logic is not measured.

It does not measure consumer throughput, consumer parallelism, or end-to-end capacity.

## Enable it

The suite is disabled by default. Set `CQRS_BENCHMARK_RABBITMQ=1` and provide the connection
details for a broker you own:

```powershell
$env:CQRS_BENCHMARK_RABBITMQ = "1"
$env:CQRS_BENCHMARK_RABBITMQ_HOST = "localhost"
$env:CQRS_BENCHMARK_RABBITMQ_PORT = "5672"
$env:CQRS_BENCHMARK_RABBITMQ_USER = "guest"
$env:CQRS_BENCHMARK_RABBITMQ_PASSWORD = "guest"
dotnet run --project tests/Benchmarks/BrokerBenchmarks -c Release
```

If the variable is absent or the host/port does not accept a TCP connection, the program prints a
skip message and exits `0`. It does not start a broker, container, or cloud resource.

The run creates the `jeninnet-cqrs-benchmarks` durable queue and the transport's conventional
exchange. Use a dedicated benchmark virtual host or broker in shared environments.

## Reading the result

BenchmarkDotNet writes its normal report. Absolute latency depends on the broker, network, and
publisher-confirm settings; treat the result as a regression signal for this path, not as a
throughput claim. The fast, broker-free suites and their baseline/regression gate live in
[`CqrsBenchmarks`](../CqrsBenchmarks/README.md) and
[`docs/benchmarks/README.md`](../../../docs/benchmarks/README.md).
