//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//
namespace Jeninnet.CQRS.Sagas.EntityFrameworkCore;

/// <summary>
/// Dedicated saga database context. Keeping it separate from the idempotency context means a saga
/// can be adopted without bringing the other durability tables; its schema is the saga table plus
/// the optional archive, routing-slip, and timeline tables.
/// </summary>
/// <param name="options">The provider options.</param>
public sealed class SagaDbContext(DbContextOptions<SagaDbContext> options) : DbContext(options) {
    /// <summary>Gets the saga table.</summary>
    public DbSet<SagaRecordEntity> Sagas => Set<SagaRecordEntity>();

    /// <summary>Gets the routing-slip table.</summary>
    public DbSet<RoutingSlipEntity> RoutingSlips => Set<RoutingSlipEntity>();

    /// <summary>Gets the archived terminal sagas.</summary>
    public DbSet<SagaArchiveRecordEntity> SagaArchive => Set<SagaArchiveRecordEntity>();

    /// <summary>Gets the append-only saga timeline.</summary>
    public DbSet<SagaTimelineRecordEntity> SagaTimeline => Set<SagaTimelineRecordEntity>();

    /// <summary>Gets the durable outbound saga effects.</summary>
    public DbSet<SagaEffectRecord> SagaEffects => Set<SagaEffectRecord>();

    /// <summary>Gets the schema version rows used by the startup schema check.</summary>
    public DbSet<SchemaVersionRecord> SchemaVersions => Set<SchemaVersionRecord>();

    /// <inheritdoc />
    protected override void OnModelCreating(ModelBuilder modelBuilder) {
        modelBuilder.Entity<SchemaVersionRecord>(static entity => {
            entity.ToTable(DurabilitySchema.TableName);
            entity.HasKey(static record => record.Component);
            entity.Property(static record => record.Component).HasMaxLength(256);
        });

        modelBuilder.Entity<SagaRecordEntity>(static entity => {
            entity.HasKey(static record => new { record.TenantId, record.StateType, record.SagaId });
            entity.Property(static record => record.TenantId).HasMaxLength(128);
            entity.Property(static record => record.StateType).HasMaxLength(1024);
            entity.Property(static record => record.SagaId).HasMaxLength(256);
            entity.Property(static record => record.State).IsRequired();
            entity.Property(static record => record.CurrentState).HasMaxLength(128);
            entity.Property(static record => record.Progress).IsRequired();
            entity.Property(static record => record.Version).IsConcurrencyToken();
            entity.HasIndex(static record => record.UpdatedAtUtc);
        });

        modelBuilder.Entity<SagaEffectRecord>(static entity => {
            entity.HasKey(static record => new { record.TenantId, record.Key });
            entity.Property(static record => record.TenantId).HasMaxLength(128);
            entity.Property(static record => record.Key).HasMaxLength(64);
            entity.Property(static record => record.SagaId).HasMaxLength(256);
            entity.Property(static record => record.StateType).HasMaxLength(1024);
            entity.Property(static record => record.MessageType).HasMaxLength(1024);
            entity.Property(static record => record.ResultType).HasMaxLength(1024);
            entity.Property(static record => record.LastErrorType).HasMaxLength(1024);
            entity.Property(static record => record.LastErrorMessage).HasMaxLength(2048);
            entity.Property(static record => record.LeaseOwner).HasMaxLength(256);
            entity.Property(static record => record.Payload).IsRequired();
            entity.HasIndex(static record => new { record.NextAttemptUtc, record.LeaseExpiresAtUtc });
            entity.HasIndex(static record => record.Key).IsUnique();
            entity.HasIndex(static record => new { record.SagaId, record.StateType });
            entity.HasOne<SagaRecordEntity>()
                .WithMany()
                .HasForeignKey(static record => new { record.TenantId, record.StateType, record.SagaId })
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<SagaArchiveRecordEntity>(static entity => {
            entity.HasKey(static record => new { record.TenantId, record.StateType, record.SagaId, record.ArchivedAtUtc });
            entity.Property(static record => record.TenantId).HasMaxLength(128);
            entity.Property(static record => record.StateType).HasMaxLength(1024);
            entity.Property(static record => record.SagaId).HasMaxLength(256);
            entity.Property(static record => record.State).IsRequired();
            entity.Property(static record => record.CurrentState).HasMaxLength(128);
            entity.Property(static record => record.Progress).IsRequired();
            entity.HasIndex(static record => record.ArchivedAtUtc);
        });

        modelBuilder.Entity<RoutingSlipEntity>(static entity => {
            entity.HasKey(static record => record.SlipId);
            entity.Property(static record => record.SlipId).HasMaxLength(128);
            entity.Property(static record => record.DefinitionName).HasMaxLength(256);
            entity.Property(static record => record.ArgumentsType).HasMaxLength(1024);
            entity.Property(static record => record.ArgumentsPayload).IsRequired();
            entity.Property(static record => record.TenantId).HasMaxLength(128);
            entity.Property(static record => record.FailedStep).HasMaxLength(256);
            entity.Property(static record => record.FailureErrorType).HasMaxLength(1024);
            entity.Property(static record => record.FailureErrorMessage).HasMaxLength(2048);
            entity.Property(static record => record.CompensationErrorType).HasMaxLength(1024);
            entity.Property(static record => record.CompensationErrorMessage).HasMaxLength(2048);
            entity.Property(static record => record.Version).IsConcurrencyToken();
            entity.HasIndex(static record => record.DefinitionName);
            entity.HasIndex(static record => record.Status);
            entity.HasIndex(static record => record.UpdatedAtUtc);
        });

        modelBuilder.Entity<SagaTimelineRecordEntity>(static entity => {
            entity.HasKey(static record => record.Id);
            entity.Property(static record => record.Id).ValueGeneratedOnAdd();
            entity.Property(static record => record.TenantId).HasMaxLength(128);
            entity.Property(static record => record.StateType).HasMaxLength(1024);
            entity.Property(static record => record.SagaId).HasMaxLength(256);
            entity.Property(static record => record.FromState).HasMaxLength(128);
            entity.Property(static record => record.ToState).HasMaxLength(128);
            entity.Property(static record => record.MessageType).HasMaxLength(1024);
            entity.Property(static record => record.Status).HasMaxLength(32);
            entity.Property(static record => record.StepId).HasMaxLength(512);
            entity.Property(static record => record.ErrorType).HasMaxLength(1024);
            entity.Property(static record => record.ErrorMessage).HasMaxLength(2048);
            entity.HasOne<SagaRecordEntity>()
                .WithMany()
                .HasForeignKey(static record => new { record.TenantId, record.StateType, record.SagaId })
                .OnDelete(DeleteBehavior.Cascade);
            entity.HasIndex(static record => new { record.TenantId, record.StateType, record.SagaId, record.TimestampUtc });
        });
    }
}
