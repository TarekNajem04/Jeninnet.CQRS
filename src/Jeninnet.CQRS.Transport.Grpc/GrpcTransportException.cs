//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//
namespace Jeninnet.CQRS.Transport.Grpc;

/// <summary>Maps a failed gRPC transport call to a transport-level exception.</summary>
public sealed class GrpcTransportException : Exception {
    /// <summary>Initializes an exception with the default failure message.</summary>
    public GrpcTransportException()
        : this("The gRPC transport call failed.", StatusCode.Unknown) {
    }

    /// <summary>Initializes an exception with a message.</summary>
    /// <param name="message">The failure message.</param>
    public GrpcTransportException(string message)
        : this(message, StatusCode.Unknown) {
    }

    /// <summary>Initializes an exception with a message and inner exception.</summary>
    /// <param name="message">The failure message.</param>
    /// <param name="innerException">The underlying exception.</param>
    public GrpcTransportException(string message, Exception innerException)
        : this(message, StatusCode.Unknown, null, innerException) {
    }

    /// <summary>Initializes the exception with a message and status.</summary>
    /// <param name="message">The human-readable failure.</param>
    /// <param name="statusCode">The gRPC status code.</param>
    /// <param name="detail">The optional server detail.</param>
    /// <param name="innerException">The underlying gRPC exception.</param>
    public GrpcTransportException(
        string message,
        StatusCode statusCode,
        string? detail = null,
        Exception? innerException = null)
        : base(message, innerException) {
        StatusCode = statusCode;
        Detail = detail;
    }

    /// <summary>Gets the gRPC status code.</summary>
    public StatusCode StatusCode { get; }

    /// <summary>Gets the optional server detail.</summary>
    public string? Detail { get; }
}
