//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//
namespace Jeninnet.CQRS.Idempotency.EntityFrameworkCore;

/// <summary>Stores the applied schema version for the idempotency durability database.</summary>
public sealed class SchemaVersionRecord : ISchemaVersionRecord {
    /// <summary>Gets or sets the component name.</summary>
    public string Component { get; set; } = string.Empty;

    /// <summary>Gets or sets the applied schema version.</summary>
    public int Version { get; set; }

    /// <summary>Gets or sets when the version was applied.</summary>
    public DateTimeOffset AppliedAtUtc { get; set; }
}
