//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//
namespace Jeninnet.CQRS.Sample.MovieManagement.Features.Movies;

/// <summary>Creates a movie with one translation and optional actors.</summary>
public sealed record CreateMovieCommand(
    Guid Id,
    DateOnly ReleaseDate,
    string Title,
    string Description,
    string LanguageCode,
    IReadOnlyList<Guid> ActorIds) : ICommand<Guid>;

/// <summary>Updates a movie and its translation for one language.</summary>
public sealed record UpdateMovieCommand(
    Guid Id,
    DateOnly ReleaseDate,
    string Title,
    string Description,
    string LanguageCode) : ICommand;

/// <summary>Soft deletes a movie.</summary>
public sealed record SoftDeleteMovieCommand(Guid Id) : ICommand;

/// <summary>Links actors to a movie.</summary>
public sealed record AddActorsToMovieCommand(Guid MovieId, IReadOnlyList<Guid> ActorIds) : ICommand;

/// <summary>Unlinks actors from a movie.</summary>
public sealed record RemoveActorsFromMovieCommand(Guid MovieId, IReadOnlyList<Guid> ActorIds) : ICommand;

/// <summary>Lists movies in a requested language.</summary>
public sealed record GetMoviesQuery(string? LanguageCode = null, bool IncludeDeleted = false) : IQuery<IReadOnlyList<MovieDto>>;

/// <summary>Gets one movie in a requested language.</summary>
public sealed record GetMovieByIdQuery(Guid Id, string? LanguageCode = null) : IQuery<MovieDto?>;

/// <summary>Validates the create-movie command.</summary>
public sealed class CreateMovieCommandValidator : Validator<CreateMovieCommand> {
    /// <inheritdoc />
    protected override void Configure(ValidatorRuleBuilder<CreateMovieCommand> builder) {
        ArgumentNullException.ThrowIfNull(builder);

        builder.RuleFor(static command => command.Title, nameof(CreateMovieCommand.Title))
               .NotEmpty().WithMessage("Title is required.")
               .MaximumLength(200).WithMessage("Title must be at most 200 characters.");

        builder.RuleFor(static command => command.Description, nameof(CreateMovieCommand.Description))
               .MaximumLength(2000).WithMessage("Description must be at most 2000 characters.");

        builder.RuleFor(static command => command.LanguageCode, nameof(CreateMovieCommand.LanguageCode))
               .NotEmpty().WithMessage("Language code is required.")
               .Length(2, 5).WithMessage("Use a two-to-five-letter language code.")
               .Must(static code => LanguageCodes.IsValid(code), "Use a two-to-five-letter language code.");

        builder.RuleFor(static command => command.ReleaseDate, nameof(CreateMovieCommand.ReleaseDate))
               .Must(static date => date != default, "Release date is required.");
    }
}

/// <summary>Validates the update-movie command.</summary>
public sealed class UpdateMovieCommandValidator : Validator<UpdateMovieCommand> {
    /// <inheritdoc />
    protected override void Configure(ValidatorRuleBuilder<UpdateMovieCommand> builder) {
        ArgumentNullException.ThrowIfNull(builder);

        builder.RuleFor(static command => command.Title, nameof(UpdateMovieCommand.Title))
               .NotEmpty().WithMessage("Title is required.")
               .MaximumLength(200).WithMessage("Title must be at most 200 characters.");

        builder.RuleFor(static command => command.Description, nameof(UpdateMovieCommand.Description))
               .MaximumLength(2000).WithMessage("Description must be at most 2000 characters.");

        builder.RuleFor(static command => command.LanguageCode, nameof(UpdateMovieCommand.LanguageCode))
               .NotEmpty().WithMessage("Language code is required.")
               .Length(2, 5).WithMessage("Use a two-to-five-letter language code.")
               .Must(static code => LanguageCodes.IsValid(code), "Use a two-to-five-letter language code.");
    }
}

/// <summary>Creates a movie.</summary>
public sealed class CreateMovieCommandHandler(IDbContextFactory<MovieDbContext> factory) : ICommandHandler<CreateMovieCommand, Guid> {
    /// <inheritdoc />
    public async Task<Guid> HandleAsync(CreateMovieCommand command, CancellationToken cancellationToken) {
        ArgumentNullException.ThrowIfNull(command);

        await using var db = await factory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        var actorIds = command.ActorIds.Distinct().ToArray();
        var actors = actorIds.Length == 0
            ? []
            : await db.Actors.Where(actor => actorIds.Contains(actor.Id) && !actor.IsDeleted).ToListAsync(cancellationToken).ConfigureAwait(false);

        if(actors.Count != actorIds.Length) {
            throw new ValidationException([new ValidationError(nameof(CreateMovieCommand.ActorIds), "One or more actors do not exist.", "ACTOR_NOT_FOUND")]);
        }

        var movie = new Movie {
            Id = command.Id == Guid.Empty ? Guid.NewGuid() : command.Id,
            ReleaseDate = command.ReleaseDate,
            Actors = actors,
            Translations = [
                new MovieTranslation {
                    LanguageCode = LanguageCodes.Normalize(command.LanguageCode),
                    Title = command.Title.Trim(),
                    Description = command.Description?.Trim() ?? string.Empty
                }
            ]
        };

        db.Movies.Add(movie);
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        return movie.Id;
    }
}

/// <summary>Updates a movie.</summary>
public sealed class UpdateMovieCommandHandler(IDbContextFactory<MovieDbContext> factory) : ICommandHandler<UpdateMovieCommand> {
    /// <inheritdoc />
    public async Task<Unit> HandleAsync(UpdateMovieCommand command, CancellationToken cancellationToken) {
        ArgumentNullException.ThrowIfNull(command);

        await using var db = await factory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        var movie = await db.Movies.Include(static item => item.Translations)
                                   .FirstOrDefaultAsync(item => item.Id == command.Id, cancellationToken)
                                   .ConfigureAwait(false)
                    ?? throw new ValidationException([new ValidationError(nameof(UpdateMovieCommand.Id), "The movie does not exist.", "MOVIE_NOT_FOUND")]);

        var language = LanguageCodes.Normalize(command.LanguageCode);
        var translation = movie.Translations.FirstOrDefault(item => string.Equals(item.LanguageCode, language, StringComparison.Ordinal));

        if(translation is null) {
            translation = new MovieTranslation { LanguageCode = language };
            movie.Translations.Add(translation);
        }

        translation.Title = command.Title.Trim();
        translation.Description = command.Description?.Trim() ?? string.Empty;
        movie.ReleaseDate = command.ReleaseDate;

        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        return Unit.Value;
    }
}

/// <summary>Soft deletes a movie.</summary>
public sealed class SoftDeleteMovieCommandHandler(IDbContextFactory<MovieDbContext> factory) : ICommandHandler<SoftDeleteMovieCommand> {
    /// <inheritdoc />
    public async Task<Unit> HandleAsync(SoftDeleteMovieCommand command, CancellationToken cancellationToken) {
        ArgumentNullException.ThrowIfNull(command);

        await using var db = await factory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        var movie = await db.Movies.FirstOrDefaultAsync(item => item.Id == command.Id, cancellationToken).ConfigureAwait(false)
                    ?? throw new ValidationException([new ValidationError(nameof(SoftDeleteMovieCommand.Id), "The movie does not exist.", "MOVIE_NOT_FOUND")]);

        movie.IsDeleted = true;
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        return Unit.Value;
    }
}

/// <summary>Links actors to a movie.</summary>
public sealed class AddActorsToMovieCommandHandler(IDbContextFactory<MovieDbContext> factory) : ICommandHandler<AddActorsToMovieCommand> {
    /// <inheritdoc />
    public async Task<Unit> HandleAsync(AddActorsToMovieCommand command, CancellationToken cancellationToken) {
        ArgumentNullException.ThrowIfNull(command);

        await using var db = await factory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        var movie = await db.Movies.Include(static item => item.Actors)
                                   .FirstOrDefaultAsync(item => item.Id == command.MovieId, cancellationToken)
                                   .ConfigureAwait(false)
                    ?? throw new ValidationException([new ValidationError(nameof(AddActorsToMovieCommand.MovieId), "The movie does not exist.", "MOVIE_NOT_FOUND")]);

        var ids = command.ActorIds.Distinct().ToArray();
        var actors = await db.Actors.Where(actor => ids.Contains(actor.Id) && !actor.IsDeleted).ToListAsync(cancellationToken).ConfigureAwait(false);

        movie.Actors.AddRange(actors.Where(actor => movie.Actors.All(existing => existing.Id != actor.Id)));

        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        return Unit.Value;
    }
}

/// <summary>Unlinks actors from a movie.</summary>
public sealed class RemoveActorsFromMovieCommandHandler(IDbContextFactory<MovieDbContext> factory) : ICommandHandler<RemoveActorsFromMovieCommand> {
    /// <inheritdoc />
    public async Task<Unit> HandleAsync(RemoveActorsFromMovieCommand command, CancellationToken cancellationToken) {
        ArgumentNullException.ThrowIfNull(command);

        await using var db = await factory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        var movie = await db.Movies.Include(static item => item.Actors)
                                   .FirstOrDefaultAsync(item => item.Id == command.MovieId, cancellationToken)
                                   .ConfigureAwait(false)
                    ?? throw new ValidationException([new ValidationError(nameof(RemoveActorsFromMovieCommand.MovieId), "The movie does not exist.", "MOVIE_NOT_FOUND")]);

        var ids = command.ActorIds.ToHashSet();
        movie.Actors.RemoveAll(actor => ids.Contains(actor.Id));

        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        return Unit.Value;
    }
}

/// <summary>Lists movies in the requested language.</summary>
public sealed class GetMoviesQueryHandler(IDbContextFactory<MovieDbContext> factory) : IQueryHandler<GetMoviesQuery, IReadOnlyList<MovieDto>> {
    /// <inheritdoc />
    public async Task<IReadOnlyList<MovieDto>> HandleAsync(GetMoviesQuery query, CancellationToken cancellationToken) {
        ArgumentNullException.ThrowIfNull(query);

        await using var db = await factory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        var language = await ResolveLanguageAsync(db, query.LanguageCode, cancellationToken).ConfigureAwait(false);
        var movies = await db.Movies.AsNoTracking()
                                    .AsSplitQuery()
                                    .Include(static item => item.Translations)
                                    .Include(static item => item.Actors)
                                    .ThenInclude(static actor => actor.Translations)
                                    .Where(item => query.IncludeDeleted || !item.IsDeleted)
                                    .OrderBy(static item => item.ReleaseDate)
                                    .ToListAsync(cancellationToken)
                                    .ConfigureAwait(false);

        return movies.ConvertAll(movie => MovieProjection.ToDto(movie, language));
    }

    internal static async Task<string> ResolveLanguageAsync(MovieDbContext db, string? requested, CancellationToken cancellationToken) {
        if(!string.IsNullOrWhiteSpace(requested)) {
            return LanguageCodes.Normalize(requested);
        }

        return await db.Languages.Where(static item => item.IsCurrent && !item.IsDeleted)
                                 .Select(static item => item.CultureCode)
                                 .FirstOrDefaultAsync(cancellationToken)
                                 .ConfigureAwait(false)
               ?? "en";
    }
}

/// <summary>Gets one movie in the requested language.</summary>
public sealed class GetMovieByIdQueryHandler(IDbContextFactory<MovieDbContext> factory) : IQueryHandler<GetMovieByIdQuery, MovieDto?> {
    /// <inheritdoc />
    public async Task<MovieDto?> HandleAsync(GetMovieByIdQuery query, CancellationToken cancellationToken) {
        ArgumentNullException.ThrowIfNull(query);

        await using var db = await factory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        var language = await GetMoviesQueryHandler.ResolveLanguageAsync(db, query.LanguageCode, cancellationToken).ConfigureAwait(false);
        var movie = await db.Movies.AsNoTracking()
                                   .AsSplitQuery()
                                   .Include(static item => item.Translations)
                                   .Include(static item => item.Actors)
                                   .ThenInclude(static actor => actor.Translations)
                                   .FirstOrDefaultAsync(item => item.Id == query.Id && !item.IsDeleted, cancellationToken)
                                   .ConfigureAwait(false);

        return movie is null ? null : MovieProjection.ToDto(movie, language);
    }
}

internal static class MovieProjection {
    internal static MovieDto ToDto(Movie movie, string language) {
        var translation = movie.Translations.FirstOrDefault(item => string.Equals(item.LanguageCode, language, StringComparison.OrdinalIgnoreCase))
                          ?? movie.Translations.FirstOrDefault();

        return new MovieDto(
            movie.Id,
            movie.ReleaseDate,
            translation?.Title ?? "(untitled)",
            translation?.Description ?? string.Empty,
            movie.Actors.ConvertAll(actor => new ActorSummaryDto(actor.Id, ActorProjection.Name(actor, language))));
    }
}
