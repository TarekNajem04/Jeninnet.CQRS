//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//
namespace Jeninnet.CQRS.Idempotency.EntityFrameworkCore;

/// <summary>Schema-version contract for <see cref="IdempotencyDbContext"/>.</summary>
public static class DurabilitySchema {
    /// <summary>The schema component name stored in the version table.</summary>
    public const string Component = "Jeninnet.CQRS.Idempotency.EntityFrameworkCore";

    /// <summary>The current schema version expected by this package.</summary>
    public const int CurrentVersion = 1;

    /// <summary>The schema version table name.</summary>
    public const string TableName = "__CqrsSchemaVersions";
}
