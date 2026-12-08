//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//
var builder = Host.CreateApplicationBuilder(args);
builder.Logging.ClearProviders();
var contentRoot = Path.Combine(AppContext.BaseDirectory, "content");

builder.Services
    .AddCqrsByReflection()
    .AddCqrsMessageSerialization()
    .AddLocalization(options => options.DefaultCulture = "en")
    .AddJsonLocalizationProviders(contentRoot, "Localization")
    .AddSingleton<IValidator<CreateGreetingCommand>, CreateGreetingCommandValidator>();

using var host = builder.Build();
using var scope = host.Services.CreateScope();
var broker = scope.ServiceProvider.GetRequiredService<ICqrsBroker>();

var english = await broker.DispatchAsync<CreateGreetingCommand, GreetingResult>(
    new CreateGreetingCommand("Ada", "en")).ConfigureAwait(false);
var arabic = await broker.DispatchAsync<CreateGreetingCommand, GreetingResult>(
    new CreateGreetingCommand("Ada", "ar")).ConfigureAwait(false);
var content = await broker.DispatchAsync<GetFamilyContentQuery, FamilyContent>(
    new GetFamilyContentQuery(contentRoot)).ConfigureAwait(false);

var invalidRejected = false;

try {
    await broker.DispatchAsync<CreateGreetingCommand, GreetingResult>(
        new CreateGreetingCommand("", "en")).ConfigureAwait(false);
}
catch(ValidationException exception) {
    invalidRejected = exception.Errors.Count > 0;
}

english.Message.Should().Contain("Ada");
arabic.Message.Should().Contain("Ada");
english.Message.Should().NotBe(arabic.Message);
content.LocalizationFileCount.Should().Be(2);
content.Cultures.Should().Equal("ar", "en");
invalidRejected.Should().BeTrue();

Console.WriteLine("=== Jeninnet family sample ===");
Console.WriteLine($"CQRS command (en): {english.Message}");
Console.WriteLine($"CQRS command (ar): {arabic.Message}");
Console.WriteLine($"Validation rejected the empty name: {invalidRejected}");
Console.WriteLine($"FileQuery found {content.LocalizationFileCount} localization file(s).");
Console.WriteLine($"Localization cultures: {string.Join(", ", content.Cultures)}");
Console.WriteLine("Assertions verified the command, query, validation, and file-query results.");
Console.WriteLine("=== Family sample complete ===");
