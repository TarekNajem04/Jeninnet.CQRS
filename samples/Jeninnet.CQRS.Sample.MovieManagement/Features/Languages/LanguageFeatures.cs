//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//
namespace Jeninnet.CQRS.Sample.MovieManagement.Features.Languages;

/// <summary>Creates a supported language.</summary>
public sealed record CreateLanguageCommand(Guid Id, string Name, string CultureCode) : ICommand<Guid>;

/// <summary>Marks one language as the current default.</summary>
public sealed record SetCurrentLanguageCommand(Guid Id) : ICommand;

/// <summary>Lists supported languages.</summary>
public sealed record GetLanguagesQuery : IQuery<IReadOnlyList<LanguageDto>>;

/// <summary>Validates the create-language command.</summary>
public sealed class CreateLanguageCommandValidator : Validator<CreateLanguageCommand> {
    /// <inheritdoc />
    protected override void Configure(ValidatorRuleBuilder<CreateLanguageCommand> builder) {
        ArgumentNullException.ThrowIfNull(builder);

        builder.RuleFor(static command => command.Name, nameof(CreateLanguageCommand.Name))
               .NotEmpty().WithMessage("Name is required.")
               .MaximumLength(100).WithMessage("Name must be at most 100 characters.");

        builder.RuleFor(static command => command.CultureCode, nameof(CreateLanguageCommand.CultureCode))
               .NotEmpty().WithMessage("Culture code is required.")
               .Length(2, 5).WithMessage("Use a two-to-five-letter culture code.")
               .Must(static code => LanguageCodes.IsValid(code), "Use a two-to-five-letter culture code.");
    }
}

/// <summary>Creates a language.</summary>
public sealed class CreateLanguageCommandHandler(IDbContextFactory<MovieDbContext> factory) : ICommandHandler<CreateLanguageCommand, Guid> {
    /// <inheritdoc />
    public async Task<Guid> HandleAsync(CreateLanguageCommand command, CancellationToken cancellationToken) {
        ArgumentNullException.ThrowIfNull(command);

        await using var db = await factory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        var code = LanguageCodes.Normalize(command.CultureCode);

        if(await db.Languages.AnyAsync(item => item.CultureCode == code && !item.IsDeleted, cancellationToken).ConfigureAwait(false)) {
            throw new ValidationException([new ValidationError(nameof(CreateLanguageCommand.CultureCode), "The language already exists.", "LANGUAGE_EXISTS")]);
        }

        var language = new Language {
            Id = command.Id == Guid.Empty ? Guid.NewGuid() : command.Id,
            Name = command.Name.Trim(),
            CultureCode = code,
            IsCurrent = !await db.Languages.AnyAsync(static item => item.IsCurrent && !item.IsDeleted, cancellationToken).ConfigureAwait(false)
        };

        db.Languages.Add(language);
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        return language.Id;
    }
}

/// <summary>Marks one language as current.</summary>
public sealed class SetCurrentLanguageCommandHandler(IDbContextFactory<MovieDbContext> factory) : ICommandHandler<SetCurrentLanguageCommand> {
    /// <inheritdoc />
    public async Task<Unit> HandleAsync(SetCurrentLanguageCommand command, CancellationToken cancellationToken) {
        ArgumentNullException.ThrowIfNull(command);

        await using var db = await factory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        var target = await db.Languages.FirstOrDefaultAsync(item => item.Id == command.Id && !item.IsDeleted, cancellationToken).ConfigureAwait(false)
                     ?? throw new ValidationException([new ValidationError(nameof(SetCurrentLanguageCommand.Id), "The language does not exist.", "LANGUAGE_NOT_FOUND")]);

        await db.Languages.Where(static item => item.IsCurrent)
                          .ExecuteUpdateAsync(static setters => setters.SetProperty(static item => item.IsCurrent, false), cancellationToken)
                          .ConfigureAwait(false);

        target.IsCurrent = true;
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        return Unit.Value;
    }
}

/// <summary>Lists languages.</summary>
public sealed class GetLanguagesQueryHandler(IDbContextFactory<MovieDbContext> factory) : IQueryHandler<GetLanguagesQuery, IReadOnlyList<LanguageDto>> {
    /// <inheritdoc />
    public async Task<IReadOnlyList<LanguageDto>> HandleAsync(GetLanguagesQuery query, CancellationToken cancellationToken) {
        ArgumentNullException.ThrowIfNull(query);

        await using var db = await factory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);

        return await db.Languages.AsNoTracking()
                                 .Where(static item => !item.IsDeleted)
                                 .OrderByDescending(static item => item.IsCurrent)
                                 .ThenBy(static item => item.Name)
                                 .Select(static item => new LanguageDto(item.Id, item.Name, item.CultureCode, item.IsCurrent))
                                 .ToListAsync(cancellationToken)
                                 .ConfigureAwait(false);
    }
}
