//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//

namespace Jeninnet.CQRS.Administration;

/// <summary>
/// Implemented by an application assembly to expose its durable admin stores to the CLI.
/// Implementations must be public, non-abstract, and have a public parameterless constructor.
/// A store may be <see langword="null"/> when that capability is not registered.
/// </summary>
public interface ICqrsAdminStoreProvider {
    /// <summary>Gets the outbox admin store, when registered.</summary>
    IOutboxAdminStore? Outbox { get; }

    /// <summary>Gets the dead-letter admin store, when registered.</summary>
    IDeadLetterAdminStore? DeadLetters { get; }

    /// <summary>Gets the deferred-message admin store, when registered.</summary>
    IDeferredAdminStore? Deferred { get; }

    /// <summary>Gets the saga admin store, when registered.</summary>
    ISagaAdminStore? Sagas { get; }
}
