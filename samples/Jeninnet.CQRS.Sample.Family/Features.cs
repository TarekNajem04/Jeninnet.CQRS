//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//
namespace Jeninnet.CQRS.Sample.Family;

public sealed record CreateGreetingCommand(string Name, string Culture) : ICommand<GreetingResult>;

public sealed record GreetingResult(string Message, string Culture);

public sealed record GetFamilyContentQuery(string ContentRoot) : IQuery<FamilyContent>;

public sealed record FamilyContent(int LocalizationFileCount, IReadOnlyList<string> Cultures);

public sealed class CreateGreetingCommandValidator : Validator<CreateGreetingCommand> {
    protected override void Configure(ValidatorRuleBuilder<CreateGreetingCommand> builder) {
        builder.RuleFor(static command => command.Name, nameof(CreateGreetingCommand.Name))
               .NotEmpty()
               .Length(2, 40);

        builder.RuleFor(static command => command.Culture, nameof(CreateGreetingCommand.Culture))
               .NotEmpty()
               .Must(static culture => culture is "en" or "ar", "Culture must be 'en' or 'ar'.");
    }
}

public sealed class CreateGreetingCommandHandler(
    IValidator<CreateGreetingCommand> validator,
    IMessageLocalizer localizer) : ICommandHandler<CreateGreetingCommand, GreetingResult> {
    public async Task<GreetingResult> HandleAsync(
        CreateGreetingCommand command,
        CancellationToken cancellationToken) {
        var validation = validator.Validate(command);

        if(!validation.IsValid) {
            throw new ValidationException(validation.Errors);
        }

        var culture = CultureInfo.GetCultureInfo(command.Culture);
        var message = await localizer.LocalizeAsync(
            "Greeting",
            new Dictionary<string, object?> { ["name"] = command.Name },
            culture,
            cancellationToken).ConfigureAwait(false);

        return new GreetingResult(
            message ?? throw new InvalidOperationException($"No greeting message for '{culture.Name}'."),
            culture.Name);
    }
}

public sealed class GetFamilyContentQueryHandler : IQueryHandler<GetFamilyContentQuery, FamilyContent> {
    public Task<FamilyContent> HandleAsync(
        GetFamilyContentQuery query,
        CancellationToken cancellationToken) {
        cancellationToken.ThrowIfCancellationRequested();

        var files = FileQueryEngine.From(query.ContentRoot)
                              .UsingGlob()
                              .Where(PatternKind.Glob, ["Localization/*.json"])
                              .Execute(cancellationToken)
                              .ToArray();
        var cultures = files
            .Select(static path => Path.GetFileNameWithoutExtension(path))
            .Where(static culture => !string.IsNullOrWhiteSpace(culture))
            .Select(static culture => culture!)
            .OrderBy(static culture => culture, StringComparer.Ordinal)
            .ToArray();

        return Task.FromResult(new FamilyContent(files.Length, cultures));
    }
}
