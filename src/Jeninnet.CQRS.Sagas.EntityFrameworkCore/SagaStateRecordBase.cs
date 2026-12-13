//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//
namespace Jeninnet.CQRS.Sagas.EntityFrameworkCore;

/// <summary>Shared persisted state for saga rows and archived terminal rows.</summary>
public abstract class SagaStateRecordBase {
    /// <summary>Gets or sets the tenant id. Part of the primary key; empty without tenancy.</summary>
    public string TenantId { get; set; } = string.Empty;

    /// <summary>Gets or sets the assembly-qualified state type name.</summary>
    public string StateType { get; set; } = string.Empty;

    /// <summary>Gets or sets the saga correlation id.</summary>
    public string SagaId { get; set; } = string.Empty;

    /// <summary>Gets or sets the serialized state payload.</summary>
    public byte[] State { get; set; } = [];

    /// <summary>Gets or sets the state name, duplicated out of the payload for queries.</summary>
    public string CurrentState { get; set; } = string.Empty;

    /// <summary>Gets or sets the JSON compensation progress.</summary>
    public string Progress { get; set; } = "{}";

    /// <summary>Gets or sets the optimistic-concurrency version.</summary>
    public long Version { get; set; }

    /// <summary>Gets or sets when the row was created, in UTC.</summary>
    public DateTimeOffset CreatedAtUtc { get; set; }

    /// <summary>Gets or sets when the row last changed, in UTC.</summary>
    public DateTimeOffset UpdatedAtUtc { get; set; }
}
