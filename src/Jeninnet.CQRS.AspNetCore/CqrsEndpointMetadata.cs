//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//
namespace Jeninnet.CQRS.AspNetCore;

/// <summary>
/// Declares an explicit CQRS endpoint. Apply it to an empty <c>static partial</c> class; the
/// source generator emits a <c>Map</c> extension method that calls the matching
/// <c>MapCqrsCommand</c>, <c>MapCqrsQuery</c>, or <c>MapCqrsStream</c> helper and attaches the
/// declared endpoint metadata. No runtime endpoint discovery or reflection is used.
/// </summary>
[AttributeUsage(AttributeTargets.Class, AllowMultiple = false, Inherited = false)]
public sealed class CqrsEndpointAttribute(Type requestType, string httpMethod, string pattern) : Attribute {
    /// <summary>Gets the command, query, or stream-query type.</summary>
    public Type RequestType { get; } = requestType ?? throw new ArgumentNullException(nameof(requestType));

    /// <summary>Gets the HTTP method, for example <c>POST</c>.</summary>
    public string HttpMethod { get; } = string.IsNullOrWhiteSpace(httpMethod)
        ? throw new ArgumentException("The HTTP method must not be empty.", nameof(httpMethod))
        : httpMethod;

    /// <summary>Gets the route pattern.</summary>
    public string Pattern { get; } = string.IsNullOrWhiteSpace(pattern)
        ? throw new ArgumentException("The route pattern must not be empty.", nameof(pattern))
        : pattern;

    /// <summary>Gets or sets the OpenAPI operation name. Defaults to the request type name.</summary>
    public string? Name { get; set; }

    /// <summary>Gets or sets the OpenAPI summary.</summary>
    public string? Summary { get; set; }

    /// <summary>Gets or sets the OpenAPI description.</summary>
    public string? Description { get; set; }

    /// <summary>Gets or sets the OpenAPI tag.</summary>
    public string? Tag { get; set; }

    /// <summary>Gets or sets whether the endpoint requires an authenticated caller.</summary>
    public bool RequireAuthorization { get; set; }

    /// <summary>Gets or sets an authorization policy name; implies authorization.</summary>
    public string? AuthorizationPolicy { get; set; }

    /// <summary>Gets or sets whether the endpoint is tenant-scoped.</summary>
    public bool TenantScoped { get; set; }

    /// <summary>Gets or sets the tenant header name. Defaults to <c>X-Tenant-Id</c>.</summary>
    public string TenantHeader { get; set; } = "X-Tenant-Id";

    /// <summary>Gets or sets whether the endpoint expects an idempotency key.</summary>
    public bool Idempotent { get; set; }

    /// <summary>Gets or sets the idempotency header name. Defaults to <c>Idempotency-Key</c>.</summary>
    public string IdempotencyHeader { get; set; } = "Idempotency-Key";
}

/// <summary>Endpoint metadata indicating that a request is scoped to a tenant header.</summary>
/// <param name="HeaderName">The header that carries the tenant id.</param>
public sealed record CqrsTenantMetadata(string HeaderName);

/// <summary>Endpoint metadata indicating that a request carries an idempotency key.</summary>
/// <param name="HeaderName">The header that carries the idempotency key.</param>
public sealed record CqrsIdempotencyMetadata(string HeaderName);
