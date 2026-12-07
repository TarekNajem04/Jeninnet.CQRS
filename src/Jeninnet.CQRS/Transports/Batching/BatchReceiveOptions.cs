//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//
namespace Jeninnet.CQRS.Transports;

/// <summary>
/// Bounds one batch delivery: how many envelopes may be handed to a batch consumer together and
/// how long the transport may wait for the batch to fill.
/// </summary>
/// <remarks>
/// The values are transport-neutral. A transport that supports batching reads them from
/// <see cref="IMessageBatchTransportHandler.BatchOptions"/> and never delivers a batch larger than
/// <see cref="MaxBatchSize"/>. The default keeps a low-latency batch: up to 32 envelopes, waiting
/// at most one second for the batch to fill. A timeout is required because a batch consumer must
/// not wait indefinitely on a quiet queue.
/// </remarks>
public sealed record BatchReceiveOptions {
    /// <summary>
    /// Gets the maximum number of envelopes in one batch. Defaults to 32; the permitted range is
    /// 1 through 10,000.
    /// </summary>
    public int MaxBatchSize { get; init; } = 32;

    /// <summary>
    /// Gets the maximum time the transport waits for a batch to fill after the first envelope
    /// arrives. Defaults to one second; the permitted range is greater than zero and at most five
    /// minutes.
    /// </summary>
    public TimeSpan BatchTimeout { get; init; } = TimeSpan.FromSeconds(1);

    /// <summary>
    /// Gets the retry policy applied to failed items inside a batch. Defaults to
    /// <see cref="EndpointRetryPolicy.None"/>; the transport retries only the failed items, never
    /// the whole batch. Transports that delegate retry to the broker may ignore this policy.
    /// </summary>
    public EndpointRetryPolicy Retry { get; init; } = EndpointRetryPolicy.None;

    /// <summary>
    /// Validates the options and throws an <see cref="EndpointConfigurationException"/> naming the
    /// consumer when a value is invalid.
    /// </summary>
    /// <param name="consumerName">The batch consumer name used in the error message.</param>
    /// <exception cref="EndpointConfigurationException">A value is outside its permitted range.</exception>
    public void Validate(string consumerName) {
        var name = StringCompat.IsNullOrWhiteSpace(consumerName) ? "batch consumer" : consumerName;

        if(MaxBatchSize is < 1 or > 10_000) {
            throw new EndpointConfigurationException(
                name,
                $"Batch consumer '{name}' has invalid max batch size {MaxBatchSize}; the size must be between 1 and 10,000.");
        }

        if(BatchTimeout <= TimeSpan.Zero || BatchTimeout > TimeSpan.FromMinutes(5)) {
            throw new EndpointConfigurationException(
                name,
                $"Batch consumer '{name}' has invalid batch timeout {BatchTimeout}; use a positive duration of at most five minutes.");
        }

        if(Retry is null) {
            throw new EndpointConfigurationException(
                name,
                $"Batch consumer '{name}' has no retry policy; use EndpointRetryPolicy.None to disable retries.");
        }

        Retry.Validate(name);
    }
}
