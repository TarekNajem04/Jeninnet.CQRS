//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//
namespace Jeninnet.CQRS.Sample.MovieManagement.Infrastructure;

/// <summary>EF Core context for the movie management sample.</summary>
public sealed class MovieDbContext(DbContextOptions<MovieDbContext> options) : DbContext(options) {
    /// <summary>Gets the movies.</summary>
    public DbSet<Movie> Movies => Set<Movie>();

    /// <summary>Gets the actors.</summary>
    public DbSet<Actor> Actors => Set<Actor>();

    /// <summary>Gets the languages.</summary>
    public DbSet<Language> Languages => Set<Language>();

    /// <inheritdoc />
    protected override void OnModelCreating(ModelBuilder modelBuilder) {
        ArgumentNullException.ThrowIfNull(modelBuilder);

        modelBuilder.Entity<Movie>(entity => {
            entity.HasKey(static movie => movie.Id);
            entity.Property(static movie => movie.ReleaseDate).IsRequired();
            entity.HasMany(static movie => movie.Translations)
                  .WithOne()
                  .HasForeignKey(static translation => translation.MovieId)
                  .OnDelete(DeleteBehavior.Cascade);
            entity.HasMany(static movie => movie.Actors)
                  .WithMany(static actor => actor.Movies)
                  .UsingEntity(static right => right.ToTable("MovieActors"));
        });

        modelBuilder.Entity<MovieTranslation>(entity => {
            entity.HasKey(static translation => new { translation.MovieId, translation.LanguageCode });
            entity.Property(static translation => translation.LanguageCode).HasMaxLength(5).IsRequired();
            entity.Property(static translation => translation.Title).HasMaxLength(200).IsRequired();
            entity.Property(static translation => translation.Description).HasMaxLength(2000);
        });

        modelBuilder.Entity<Actor>(entity => {
            entity.HasKey(static actor => actor.Id);
            entity.Property(static actor => actor.BirthDate).IsRequired();
            entity.HasMany(static actor => actor.Translations)
                  .WithOne()
                  .HasForeignKey(static translation => translation.ActorId)
                  .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<ActorTranslation>(entity => {
            entity.HasKey(static translation => new { translation.ActorId, translation.LanguageCode });
            entity.Property(static translation => translation.LanguageCode).HasMaxLength(5).IsRequired();
            entity.Property(static translation => translation.Name).HasMaxLength(200).IsRequired();
            entity.Property(static translation => translation.Biography).HasMaxLength(2000);
        });

        modelBuilder.Entity<Language>(entity => {
            entity.HasKey(static language => language.Id);
            entity.Property(static language => language.Name).HasMaxLength(100).IsRequired();
            entity.Property(static language => language.CultureCode).HasMaxLength(10).IsRequired();
            entity.HasIndex(static language => language.CultureCode).IsUnique();
        });
    }
}
