//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//
namespace Jeninnet.CQRS.Testing;

/// <summary>
/// One deterministic action applied by <see cref="FaultInjectingTransport"/>.
/// </summary>
public enum FaultInjectionAction {
    /// <summary>Deliver normally.</summary>
    Pass = 0,

    /// <summary>Accept the call without delivering it.</summary>
    Drop = 1,

    /// <summary>Deliver the message twice.</summary>
    Duplicate = 2,

    /// <summary>Wait for the configured delay, then deliver once.</summary>
    Delay = 3,

    /// <summary>Buffer the delivery and release a batch in reverse order.</summary>
    Reorder = 4,

    /// <summary>Deliver once, then report an acknowledgement failure.</summary>
    FailAck = 5,
}
