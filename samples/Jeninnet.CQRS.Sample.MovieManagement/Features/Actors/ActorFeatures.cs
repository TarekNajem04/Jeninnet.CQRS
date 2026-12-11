//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//
namespace Jeninnet.CQRS.Sample.MovieManagement.Features.Actors;

/// <summary>Creates an actor with one translation.</summary>
public sealed record CreateActorCommand(
    Guid Id,
    DateOnly BirthDate,
    string Name,
    string Biography,
    string LanguageCode) : ICommand<Guid>;

/// <summary>Updates an actor and their translation for one language.</summary>
public sealed record UpdateActorCommand(
    Guid Id,
    DateOnly BirthDate,
    string Name,
    string Biography,
    string LanguageCode) : ICommand;

/// <summary>Soft deletes an actor.</summary>
public sealed record SoftDeleteActorCommand(Guid Id) : ICommand;

/// <summary>Lists actors in a requested language.</summary>
public sealed record GetActorsQuery(string? LanguageCode = null) : IQuery<IReadOnlyList<ActorDto>>;

/// <summary>Validates the create-actor command.</summary>
public sealed class CreateActorCommandValidator : Validator<CreateActorCommand> {
    /// <inheritdoc />
    protected override void Configure(ValidatorRuleBuilder<CreateActorCommand> builder) {
        ArgumentNullException.ThrowIfNull(builder);

        builder.RuleFor(static command => command.Name, nameof(CreateActorCommand.Name))
               .NotEmpty().WithMessage("Name is required.")
               .MaximumLength(200).WithMessage("Name must be at most 200 characters.");

        builder.RuleFor(static command => command.Biography, nameof(CreateActorCommand.Biography))
               .MaximumLength(2000).WithMessage("Biography must be at most 2000 characters.");

        builder.RuleFor(static command => command.LanguageCode, nameof(CreateActorCommand.LanguageCode))
               .NotEmpty().WithMessage("Language code is required.")
               .Length(2, 5).WithMessage("Use a two-to-five-letter language code.")
               .Must(static code => LanguageCodes.IsValid(code), "Use a two-to-five-letter language code.");

        builder.RuleFor(static command => command.BirthDate, nameof(CreateActorCommand.BirthDate))
               .Must(static date => date != default, "Birth date is required.");
    }
}

/// <summary>Creates an actor.</summary>
public sealed class CreateActorCommandHandler(IDbContextFactory<MovieDbContext> factory) : ICommandHandler<CreateActorCommand, Guid> {
    /// <inheritdoc />
    public async Task<Guid> HandleAsync(CreateActorCommand command, CancellationToken cancellationToken) {
        ArgumentNullException.ThrowIfNull(command);

        await using var db = await factory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        var actor = new Actor {
            Id = command.Id == Guid.Empty ? Guid.NewGuid() : command.Id,
            BirthDate = command.BirthDate,
            Translations = [
                new ActorTranslation {
                    LanguageCode = LanguageCodes.Normalize(command.LanguageCode),
                    Name = command.Name.Trim(),
                    Biography = command.Biography?.Trim() ?? string.Empty
                }
            ]
        };

        db.Actors.Add(actor);
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        return actor.Id;
    }
}

/// <summary>Updates an actor.</summary>
public sealed class UpdateActorCommandHandler(IDbContextFactory<MovieDbContext> factory) : ICommandHandler<UpdateActorCommand> {
    /// <inheritdoc />
    public async Task<Unit> HandleAsync(UpdateActorCommand command, CancellationToken cancellationToken) {
        ArgumentNullException.ThrowIfNull(command);

        await using var db = await factory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        var actor = await db.Actors.Include(static item => item.Translations)
                                   .FirstOrDefaultAsync(item => item.Id == command.Id, cancellationToken)
                                   .ConfigureAwait(false)
                    ?? throw new ValidationException([new ValidationError(nameof(UpdateActorCommand.Id), "The actor does not exist.", "ACTOR_NOT_FOUND")]);

        var language = LanguageCodes.Normalize(command.LanguageCode);
        var translation = actor.Translations.FirstOrDefault(item => string.Equals(item.LanguageCode, language, StringComparison.Ordinal));

        if(translation is null) {
            translation = new ActorTranslation { LanguageCode = language };
            actor.Translations.Add(translation);
        }

        translation.Name = command.Name.Trim();
        translation.Biography = command.Biography?.Trim() ?? string.Empty;
        actor.BirthDate = command.BirthDate;

        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        return Unit.Value;
    }
}

/// <summary>Soft deletes an actor.</summary>
public sealed class SoftDeleteActorCommandHandler(IDbContextFactory<MovieDbContext> factory) : ICommandHandler<SoftDeleteActorCommand> {
    /// <inheritdoc />
    public async Task<Unit> HandleAsync(SoftDeleteActorCommand command, CancellationToken cancellationToken) {
        ArgumentNullException.ThrowIfNull(command);

        await using var db = await factory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        var actor = await db.Actors.FirstOrDefaultAsync(item => item.Id == command.Id, cancellationToken).ConfigureAwait(false)
                    ?? throw new ValidationException([new ValidationError(nameof(SoftDeleteActorCommand.Id), "The actor does not exist.", "ACTOR_NOT_FOUND")]);

        actor.IsDeleted = true;
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        return Unit.Value;
    }
}

/// <summary>Lists actors in the requested language.</summary>
public sealed class GetActorsQueryHandler(IDbContextFactory<MovieDbContext> factory) : IQueryHandler<GetActorsQuery, IReadOnlyList<ActorDto>> {
    /// <inheritdoc />
    public async Task<IReadOnlyList<ActorDto>> HandleAsync(GetActorsQuery query, CancellationToken cancellationToken) {
        ArgumentNullException.ThrowIfNull(query);

        await using var db = await factory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        var language = await Movies.GetMoviesQueryHandler.ResolveLanguageAsync(db, query.LanguageCode, cancellationToken).ConfigureAwait(false);
        var actors = await db.Actors.AsNoTracking()
                                    .AsSplitQuery()
                                    .Include(static item => item.Translations)
                                    .Include(static item => item.Movies)
                                    .ThenInclude(static movie => movie.Translations)
                                    .Where(static item => !item.IsDeleted)
                                    .OrderBy(static item => item.BirthDate)
                                    .ToListAsync(cancellationToken)
                                    .ConfigureAwait(false);

        return actors.ConvertAll(actor => new ActorDto(
            actor.Id,
            actor.BirthDate,
            ActorProjection.Name(actor, language),
            ActorProjection.Biography(actor, language),
            actor.Movies.Where(static movie => !movie.IsDeleted)
                        .Select(movie => new MovieSummaryDto(movie.Id, MovieProjection.ToDto(movie, language).Title))
                        .ToList()));
    }
}

internal static class ActorProjection {
    internal static string Name(Actor actor, string language) {
        var translation = actor.Translations.FirstOrDefault(item => string.Equals(item.LanguageCode, language, StringComparison.OrdinalIgnoreCase))
                          ?? actor.Translations.FirstOrDefault();

        return translation?.Name ?? "(unnamed)";
    }

    internal static string Biography(Actor actor, string language) {
        var translation = actor.Translations.FirstOrDefault(item => string.Equals(item.LanguageCode, language, StringComparison.OrdinalIgnoreCase))
                          ?? actor.Translations.FirstOrDefault();

        return translation?.Biography ?? string.Empty;
    }
}
