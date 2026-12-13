//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//
namespace Jeninnet.CQRS.Durability.EntityFrameworkCore;

/// <summary>
/// Contract implemented by each durability package's schema-version entity. The shared schema
/// engine uses it to stamp and read the component version without duplicating per-package code.
/// </summary>
public interface ISchemaVersionRecord {
    /// <summary>Gets or sets the durability component name.</summary>
    string Component { get; set; }

    /// <summary>Gets or sets the applied schema version.</summary>
    int Version { get; set; }

    /// <summary>Gets or sets when the version was applied.</summary>
    DateTimeOffset AppliedAtUtc { get; set; }
}
