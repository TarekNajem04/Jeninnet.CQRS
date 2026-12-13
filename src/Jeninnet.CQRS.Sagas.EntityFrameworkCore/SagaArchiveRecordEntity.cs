//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//
namespace Jeninnet.CQRS.Sagas.EntityFrameworkCore;

/// <summary>Archived copy of a terminal saga row, with the archival timestamp.</summary>
public sealed class SagaArchiveRecordEntity : SagaStateRecordBase {
    /// <summary>Gets or sets when the row moved to the archive, in UTC.</summary>
    public DateTimeOffset ArchivedAtUtc { get; set; }
}
