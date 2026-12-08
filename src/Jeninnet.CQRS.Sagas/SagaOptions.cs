//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//
namespace Jeninnet.CQRS.Sagas;

/// <summary>
/// Options for the saga executor.
/// </summary>
public sealed class SagaOptions {
    /// <summary>
    /// Gets or sets how many times a version conflict is retried before it surfaces. Defaults to
    /// 10, mirroring the idempotency store. Each retry reloads the row and re-evaluates the
    /// transition, so effects are never applied to a stale in-memory copy.
    /// </summary>
    public int MaxConcurrencyRetries { get; set; } = 10;

    /// <summary>
    /// Gets or sets whether newly committed effects are dispatched immediately in addition to the
    /// durable effect row. Defaults to <see langword="true"/>; disable it in crash-window tests or
    /// when a separate worker owns effect dispatch.
    /// </summary>
    public bool DispatchEffectsImmediately { get; set; } = true;

    /// <summary>Gets or sets how many due effects one effect-pump pass leases. Defaults to 32.</summary>
    public int EffectBatchSize { get; set; } = 32;

    /// <summary>Gets or sets how often an idle effect pump polls. Defaults to one second.</summary>
    public TimeSpan EffectPollInterval { get; set; } = TimeSpan.FromSeconds(1);

    /// <summary>
    /// Gets or sets how long an effect worker owns a leased row. Defaults to 30 seconds; keep it
    /// above the normal handler or deferral time.
    /// </summary>
    public TimeSpan EffectLeaseDuration { get; set; } = TimeSpan.FromSeconds(30);

    /// <summary>Gets or sets how many failed effect executions are retried. Defaults to 10.</summary>
    public int EffectMaxAttempts { get; set; } = 10;

    /// <summary>Gets or sets the first retry delay after a failed effect. Defaults to one second.</summary>
    public TimeSpan EffectInitialRetryDelay { get; set; } = TimeSpan.FromSeconds(1);

    /// <summary>Gets or sets the effect backoff ceiling. Defaults to five minutes.</summary>
    public TimeSpan EffectMaxRetryDelay { get; set; } = TimeSpan.FromMinutes(5);

    /// <summary>Gets or sets the effect exponential-backoff multiplier. Defaults to 2.</summary>
    public double EffectBackoffMultiplier { get; set; } = 2;
}
