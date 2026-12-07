//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//
namespace Jeninnet.CQRS.Testing;

/// <summary>
/// Raised by <see cref="FaultInjectingTransport"/> when a delivery reached the inner transport but
/// the simulated broker acknowledgement failed.
/// </summary>
// RCS1194 (full BCL constructor set) is deliberately not applied: the action is fundamental
// to the test failure and serialization constructors are omitted per SYSLIB0051.
#pragma warning disable RCS1194 // Justification: action is fundamental; serialization ctor omitted per SYSLIB0051.
public sealed class TransportFaultException : Exception {
    /// <summary>Initializes the exception.</summary>
    /// <param name="message">A generic description of the simulated failure.</param>
    /// <param name="action">The fault action that produced the failure.</param>
    public TransportFaultException(string message, FaultInjectionAction action)
        : base(message) {
        if(string.IsNullOrWhiteSpace(message)) {
            throw new ArgumentException("The fault message must not be empty.", nameof(message));
        }

        Action = action;
    }

    /// <summary>Gets the fault action that produced the failure.</summary>
    public FaultInjectionAction Action { get; }
}
#pragma warning restore RCS1194
