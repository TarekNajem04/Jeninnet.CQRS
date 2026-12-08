//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//
namespace Jeninnet.CQRS.Transports;

/// <summary>
/// Test and fault-injection seam: forces a transport's completion/acknowledgement step to fail for
/// a message so the at-least-once contract can be asserted without a broker fault.
/// </summary>
/// <remarks>
/// Production hosts must not register an implementation. The seam exists so the shared transport
/// contract suite can prove that a completion failure redelivers an already-handled message instead
/// of losing it or treating it as a handler failure.
/// </remarks>
public interface ITransportFaultInjector {
    /// <summary>Returns true when the completion for <paramref name="messageId"/> should fail.</summary>
    /// <param name="messageId">The envelope's message id.</param>
    /// <returns><see langword="true"/> to throw from the completion step.</returns>
    bool ShouldFailCompletion(string messageId);
}
