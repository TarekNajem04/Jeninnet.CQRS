//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//
namespace Jeninnet.CQRS.Sample.MovieManagement.Tests;

[TestClass]
public sealed class MovieManagementTests {
    [TestMethod]
    public async Task CreateMovie_PersistsMovieAndTranslationAsync() {
        var path = NewDatabasePath();

        try {
            await using var provider = await BuildProviderAsync(path);
            using var scope = provider.CreateScope();
            var broker = scope.ServiceProvider.GetRequiredService<ICqrsBroker>();

            var id = await broker.DispatchAsync<CreateMovieCommand, Guid>(new CreateMovieCommand(
                Guid.Empty,
                new DateOnly(2024, 1, 12),
                "Arrival",
                "First contact changes everything.",
                "en",
                [])).ConfigureAwait(false);

            id.Should().NotBe(Guid.Empty);

            await using var db = await scope.ServiceProvider
                .GetRequiredService<IDbContextFactory<MovieDbContext>>()
                .CreateDbContextAsync()
                .ConfigureAwait(false);
            var movie = await db.Movies.Include(static item => item.Translations)
                                       .SingleAsync(item => item.Id == id)
                                       .ConfigureAwait(false);

            movie.ReleaseDate.Should().Be(new DateOnly(2024, 1, 12));
            movie.Translations.Single().Title.Should().Be("Arrival");
        }
        finally {
            DeleteDatabase(path);
        }
    }

    [TestMethod]
    public async Task CreateMovie_WithEmptyTitle_IsRejectedAsync() {
        var path = NewDatabasePath();

        try {
            await using var provider = await BuildProviderAsync(path);
            using var scope = provider.CreateScope();
            var broker = scope.ServiceProvider.GetRequiredService<ICqrsBroker>();
            ValidationException? caught = null;

            try {
                await broker.DispatchAsync<CreateMovieCommand, Guid>(new CreateMovieCommand(
                    Guid.Empty,
                    new DateOnly(2024, 1, 12),
                    " ",
                    "Missing title.",
                    "en",
                    [])).ConfigureAwait(false);
            }
            catch(ValidationException exception) {
                caught = exception;
            }

            caught.Should().NotBeNull();
            caught!.Errors.Should().Contain(static error => error.MemberName == nameof(CreateMovieCommand.Title));
        }
        finally {
            DeleteDatabase(path);
        }
    }

    [TestMethod]
    public async Task GetMovies_ReturnsRequestedTranslationAsync() {
        var path = NewDatabasePath();

        try {
            await using var provider = await BuildProviderAsync(path);
            using var scope = provider.CreateScope();

            await using(var db = await scope.ServiceProvider
                .GetRequiredService<IDbContextFactory<MovieDbContext>>()
                .CreateDbContextAsync()
                .ConfigureAwait(false)) {
                db.Movies.Add(new Movie {
                    ReleaseDate = new DateOnly(1999, 3, 31),
                    Translations = [
                        new MovieTranslation { LanguageCode = "en", Title = "The Matrix", Description = "Simulation." },
                        new MovieTranslation { LanguageCode = "ar", Title = "المصفوفة", Description = "محاكاة." }
                    ]
                });
                await db.SaveChangesAsync().ConfigureAwait(false);
            }

            var broker = scope.ServiceProvider.GetRequiredService<ICqrsBroker>();
            var movies = await broker.DispatchAsync<GetMoviesQuery, IReadOnlyList<MovieDto>>(new GetMoviesQuery("ar")).ConfigureAwait(false);

            movies.Should().HaveCount(1);
            movies[0].Title.Should().Be("المصفوفة");
        }
        finally {
            DeleteDatabase(path);
        }
    }

    [TestMethod]
    public async Task CreateActor_And_GetActorsAsync() {
        var path = NewDatabasePath();

        try {
            await using var provider = await BuildProviderAsync(path);
            using var scope = provider.CreateScope();
            var broker = scope.ServiceProvider.GetRequiredService<ICqrsBroker>();

            var id = await broker.DispatchAsync<CreateActorCommand, Guid>(new CreateActorCommand(
                Guid.Empty,
                new DateOnly(1964, 9, 2),
                "Keanu Reeves",
                "Canadian actor.",
                "en")).ConfigureAwait(false);

            var actors = await broker.DispatchAsync<GetActorsQuery, IReadOnlyList<ActorDto>>(new GetActorsQuery("en")).ConfigureAwait(false);

            actors.Should().HaveCount(1);
            actors[0].Id.Should().Be(id);
            actors[0].Name.Should().Be("Keanu Reeves");
        }
        finally {
            DeleteDatabase(path);
        }
    }

    [TestMethod]
    public async Task CreateLanguage_And_SetCurrentAsync() {
        var path = NewDatabasePath();

        try {
            await using var provider = await BuildProviderAsync(path);
            using var scope = provider.CreateScope();
            var broker = scope.ServiceProvider.GetRequiredService<ICqrsBroker>();

            await broker.DispatchAsync<CreateLanguageCommand, Guid>(new CreateLanguageCommand(Guid.Empty, "English", "en")).ConfigureAwait(false);
            var arabic = await broker.DispatchAsync<CreateLanguageCommand, Guid>(new CreateLanguageCommand(Guid.Empty, "العربية", "ar")).ConfigureAwait(false);
            await broker.DispatchAsync(new SetCurrentLanguageCommand(arabic)).ConfigureAwait(false);

            var languages = await broker.DispatchAsync<GetLanguagesQuery, IReadOnlyList<LanguageDto>>(new GetLanguagesQuery()).ConfigureAwait(false);

            languages.Should().HaveCount(2);
            languages.Single(static language => language.CultureCode == "ar").IsCurrent.Should().BeTrue();
            languages.Single(static language => language.CultureCode == "en").IsCurrent.Should().BeFalse();
        }
        finally {
            DeleteDatabase(path);
        }
    }

    [TestMethod]
    public async Task ScanPosters_MatchesFileNamesToMovieTitlesAsync() {
        var path = NewDatabasePath();
        var posters = Path.Combine(Path.GetTempPath(), $"movie-posters-{Guid.NewGuid():N}");

        try {
            Directory.CreateDirectory(posters);
            await File.WriteAllBytesAsync(Path.Combine(posters, "The Matrix.png"), [0x89, 0x50, 0x4E, 0x47]).ConfigureAwait(false);

            await using var provider = await BuildProviderAsync(path);
            using var scope = provider.CreateScope();

            await using(var db = await scope.ServiceProvider
                .GetRequiredService<IDbContextFactory<MovieDbContext>>()
                .CreateDbContextAsync()
                .ConfigureAwait(false)) {
                db.Movies.Add(new Movie {
                    ReleaseDate = new DateOnly(1999, 3, 31),
                    Translations = [new MovieTranslation { LanguageCode = "en", Title = "The Matrix", Description = "Simulation." }]
                });
                await db.SaveChangesAsync().ConfigureAwait(false);
            }

            var broker = scope.ServiceProvider.GetRequiredService<ICqrsBroker>();
            var matches = await broker.DispatchAsync<ScanMoviePostersQuery, IReadOnlyList<PosterMatch>>(
                new ScanMoviePostersQuery(posters, "en")).ConfigureAwait(false);

            matches.Should().HaveCount(1);
            matches[0].Title.Should().Be("The Matrix");
        }
        finally {
            DeleteDatabase(path);

            if(Directory.Exists(posters)) {
                Directory.Delete(posters, recursive: true);
            }
        }
    }

    private static async Task<ServiceProvider> BuildProviderAsync(string path) {
        var services = new ServiceCollection();

        services.AddLogging();
        services.AddCqrs();
        services.AddCqrsValidationBehavior();
        services.AddDbContextFactory<MovieDbContext>(options => options.UseSqlite($"Data Source={path};Pooling=False"));
        services.AddScoped<IValidator<CreateMovieCommand>, CreateMovieCommandValidator>();
        services.AddScoped<IValidator<UpdateMovieCommand>, UpdateMovieCommandValidator>();
        services.AddScoped<IValidator<CreateActorCommand>, CreateActorCommandValidator>();
        services.AddScoped<IValidator<CreateLanguageCommand>, CreateLanguageCommandValidator>();

        var provider = services.BuildServiceProvider();

        await using(var scope = provider.CreateAsyncScope()) {
            var factory = scope.ServiceProvider.GetRequiredService<IDbContextFactory<MovieDbContext>>();
            await using var db = await factory.CreateDbContextAsync().ConfigureAwait(false);
            await db.Database.EnsureCreatedAsync().ConfigureAwait(false);
        }

        return provider;
    }

    private static string NewDatabasePath() =>
        Path.Combine(Path.GetTempPath(), $"movie-management-{Guid.NewGuid():N}.db");

    private static void DeleteDatabase(string path) {
        if(File.Exists(path)) {
            File.Delete(path);
        }
    }
}
