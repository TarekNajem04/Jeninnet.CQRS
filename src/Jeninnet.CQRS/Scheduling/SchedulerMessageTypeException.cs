//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//
namespace Jeninnet.CQRS.Scheduling;

/// <summary>Thrown when a scheduled message type cannot be resolved after a restart.</summary>
public sealed class SchedulerMessageTypeException : InvalidOperationException {
    /// <summary>Initializes an exception with no message type or schedule key.</summary>
    public SchedulerMessageTypeException()
        : this(string.Empty, string.Empty) {
    }

    /// <summary>Initializes the exception with a custom message.</summary>
    /// <param name="message">The failure message.</param>
    public SchedulerMessageTypeException(string? message)
        : base(message) {
        MessageType = string.Empty;
        ScheduleKey = string.Empty;
    }

    /// <summary>Initializes the exception with a custom message and inner exception.</summary>
    /// <param name="message">The failure message.</param>
    /// <param name="innerException">The underlying failure, if any.</param>
    public SchedulerMessageTypeException(string? message, Exception? innerException)
        : base(message, innerException) {
        MessageType = string.Empty;
        ScheduleKey = string.Empty;
    }

    /// <summary>Initializes the exception.</summary>
    /// <param name="messageType">The unresolved type name.</param>
    /// <param name="scheduleKey">The schedule key.</param>
    public SchedulerMessageTypeException(string messageType, string scheduleKey)
        : base($"Scheduled message type '{messageType}' for schedule '{scheduleKey}' could not be resolved.") {
        MessageType = messageType ?? throw new ArgumentNullException(nameof(messageType));
        ScheduleKey = scheduleKey ?? throw new ArgumentNullException(nameof(scheduleKey));
    }

    /// <summary>Gets the unresolved type name.</summary>
    public string MessageType { get; }

    /// <summary>Gets the schedule key.</summary>
    public string ScheduleKey { get; }
}
