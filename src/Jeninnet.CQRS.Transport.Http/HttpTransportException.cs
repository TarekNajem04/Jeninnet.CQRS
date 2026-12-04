//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//
namespace Jeninnet.CQRS.Transport.Http;

/// <summary>Thrown when the remote HTTP endpoint rejects a message.</summary>
public sealed class HttpTransportException : InvalidOperationException {
    /// <summary>Initializes an exception with a generic transport failure.</summary>
    public HttpTransportException()
        : this(default, null, "The HTTP transport rejected the message.") {
    }

    /// <summary>Initializes the exception with a custom message.</summary>
    /// <param name="message">The human-readable failure.</param>
    public HttpTransportException(string? message)
        : this(default, null, message ?? string.Empty) {
    }

    /// <summary>Initializes the exception with a custom message and inner exception.</summary>
    /// <param name="message">The human-readable failure.</param>
    /// <param name="innerException">The underlying failure, if any.</param>
    public HttpTransportException(string? message, Exception? innerException)
        : base(message, innerException) {
        StatusCode = default;
        ResponseBody = null;
    }

    /// <summary>Initializes the exception.</summary>
    /// <param name="statusCode">The HTTP response status.</param>
    /// <param name="responseBody">The response body, when available.</param>
    /// <param name="message">The human-readable failure.</param>
    public HttpTransportException(System.Net.HttpStatusCode statusCode, string? responseBody, string message) : base(message) {
        StatusCode = statusCode;
        ResponseBody = responseBody;
    }

    /// <summary>Gets the HTTP response status.</summary>
    public System.Net.HttpStatusCode StatusCode { get; }

    /// <summary>Gets the response body, when available.</summary>
    public string? ResponseBody { get; }
}
