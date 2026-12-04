//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//
namespace Jeninnet.CQRS.Sagas;

/// <summary>
/// Thrown when a saga save loses the optimistic-concurrency race. The dispatcher retries bounded
/// by <see cref="SagaOptions.MaxConcurrencyRetries"/>; external callers see the final failure.
/// </summary>
public sealed class SagaConcurrencyException : InvalidOperationException {
    /// <summary>Initializes an exception with no saga identity or version details.</summary>
    public SagaConcurrencyException()
        : this(string.Empty, typeof(object), -1, -1) {
    }

    /// <summary>Initializes the exception with a custom message.</summary>
    /// <param name="message">The failure message.</param>
    public SagaConcurrencyException(string? message)
        : base(message) {
        SagaId = string.Empty;
        StateType = typeof(object);
        ExpectedVersion = -1;
        ActualVersion = -1;
    }

    /// <summary>Initializes the exception with a custom message and inner exception.</summary>
    /// <param name="message">The failure message.</param>
    /// <param name="innerException">The underlying failure, if any.</param>
    public SagaConcurrencyException(string? message, Exception? innerException)
        : base(message, innerException) {
        SagaId = string.Empty;
        StateType = typeof(object);
        ExpectedVersion = -1;
        ActualVersion = -1;
    }

    /// <summary>Initializes the exception for a lost version race.</summary>
    /// <param name="sagaId">The correlation id.</param>
    /// <param name="stateType">The concrete state type.</param>
    /// <param name="expectedVersion">The version the writer expected.</param>
    /// <param name="actualVersion">The version found, or -1 when an insert collided.</param>
    /// <param name="innerException">The provider exception, when available.</param>
    public SagaConcurrencyException(
        string sagaId,
        Type stateType,
        long expectedVersion,
        long actualVersion,
        Exception? innerException = null)
        : base(BuildConcurrencyMessage(sagaId, stateType, expectedVersion, actualVersion), innerException) {
        SagaId = sagaId;
        StateType = stateType;
        ExpectedVersion = expectedVersion;
        ActualVersion = actualVersion;
    }

    private static string BuildConcurrencyMessage(
        string sagaId,
        Type stateType,
        long expectedVersion,
        long actualVersion) {
        Guard.NotNull(sagaId);
        Guard.NotNull(stateType);

        return $"Saga '{sagaId}' ({stateType.Name}) changed concurrently: expected version {expectedVersion}, found {actualVersion}.";
    }

    /// <summary>Gets the correlation id.</summary>
    public string SagaId { get; }

    /// <summary>Gets the concrete state type.</summary>
    public Type StateType { get; }

    /// <summary>Gets the version the writer expected.</summary>
    public long ExpectedVersion { get; }

    /// <summary>Gets the version found, or -1 for an insert collision.</summary>
    public long ActualVersion { get; }
}

/// <summary>
/// Thrown when a machine's correlation function returns no id. A saga event without a correlation
/// id is a configuration error, not an ignorable out-of-order event.
/// </summary>
public sealed class SagaCorrelationException : InvalidOperationException {
    /// <summary>Initializes an exception without a specific message type.</summary>
    public SagaCorrelationException()
        : this(typeof(object)) {
    }

    /// <summary>Initializes the exception with a custom message.</summary>
    /// <param name="message">The failure message.</param>
    public SagaCorrelationException(string? message)
        : base(message) {
        MessageType = typeof(object);
    }

    /// <summary>Initializes the exception with a custom message and inner exception.</summary>
    /// <param name="message">The failure message.</param>
    /// <param name="innerException">The underlying failure, if any.</param>
    public SagaCorrelationException(string? message, Exception? innerException)
        : base(message, innerException) {
        MessageType = typeof(object);
    }

    /// <summary>Initializes the exception for an empty correlation id.</summary>
    /// <param name="messageType">The event message type.</param>
    public SagaCorrelationException(Type messageType)
        : base(BuildCorrelationMessage(messageType)) {
        MessageType = messageType;
    }

    private static string BuildCorrelationMessage(Type messageType) {
        Guard.NotNull(messageType);

        return $"The saga correlation function for '{messageType.FullName}' returned an empty id.";
    }

    /// <summary>Gets the event message type whose correlation failed.</summary>
    public Type MessageType { get; }
}
