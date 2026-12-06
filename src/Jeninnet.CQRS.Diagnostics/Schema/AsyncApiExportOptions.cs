//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//
namespace Jeninnet.CQRS.Diagnostics.Schema;

/// <summary>
/// The direction an application implements for one message in an AsyncAPI document.
/// </summary>
public enum AsyncApiMessageRole {
    /// <summary>The application sends the message (event egress).</summary>
    Send = 0,

    /// <summary>The application receives the message (command or query ingress).</summary>
    Receive = 1,
}

/// <summary>
/// One deterministic channel route for a message type. The address is transport-neutral metadata;
/// the AsyncAPI writer never connects to a broker and never emits credentials.
/// </summary>
/// <param name="Address">The channel address, such as a queue name or topic name.</param>
/// <param name="Role">Whether the application sends or receives the message on that channel.</param>
public sealed record AsyncApiMessageRoute(string Address, AsyncApiMessageRole Role = AsyncApiMessageRole.Receive);

/// <summary>
/// Options for deterministic AsyncAPI 3.x export. The defaults produce a broker-neutral document
/// with no servers or endpoints; supply <see cref="Routes"/> to use the application's actual
/// topology from <see cref="Transports.TransportNamingConvention"/> or broker configuration.
/// </summary>
public sealed class AsyncApiExportOptions {
    /// <summary>Gets or sets the document title. Defaults to a generic CQRS application title.</summary>
    public string Title { get; set; } = "Jeninnet CQRS application";

    /// <summary>Gets or sets the API version shown in the AsyncAPI info object. Defaults to 1.0.0.</summary>
    public string Version { get; set; } = "1.0.0";

    /// <summary>Gets or sets an optional description for the AsyncAPI info object.</summary>
    public string? Description { get; set; }

    /// <summary>
    /// Gets or sets the default payload media type. When omitted, the writer uses the single
    /// content type shared by every message, or emits only per-message content types when mixed.
    /// </summary>
    public string? DefaultContentType { get; set; }

    /// <summary>
    /// Gets or sets routes keyed by message full type name. Missing messages receive a deterministic
    /// <c>cqrs.{full-name}</c> receive channel so the output is still stable.
    /// </summary>
    public IReadOnlyDictionary<string, AsyncApiMessageRoute>? Routes { get; set; }
}
