//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//
namespace Jeninnet.CQRS.Idempotency.EntityFrameworkCore;

/// <summary>Controls schema validation and explicit migration for <see cref="IdempotencyDbContext"/>.</summary>
public sealed class DurabilitySchemaOptions {
    /// <summary>Gets or sets a value indicating whether startup validates the stored schema version.</summary>
    public bool ValidateSchemaOnStartup { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether startup applies pending SQL migrations when the
    /// database is missing a version row or is behind. Default is <see langword="false"/>.
    /// </summary>
    public bool AutoMigrateOnStartup { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether an existing database that has known tables but no
    /// version row may be stamped as the current version during explicit migration.
    /// </summary>
    public bool StampCurrentVersionWhenMissing { get; set; } = true;
}
