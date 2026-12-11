//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//
namespace Jeninnet.CQRS.Sample.MovieManagement.Infrastructure;

/// <summary>Seeds a small movie catalogue for the sample.</summary>
public static class MovieSeed {
    /// <summary>Adds the demo languages, actors, and movies when the database is empty.</summary>
    public static async Task SeedAsync(MovieDbContext db, CancellationToken cancellationToken = default) {
        ArgumentNullException.ThrowIfNull(db);

        if(await db.Movies.AnyAsync(cancellationToken).ConfigureAwait(false)) {
            return;
        }

        var english = new Language { Name = "English", CultureCode = "en", IsCurrent = true };
        var arabic = new Language { Name = "العربية", CultureCode = "ar" };
        var dutch = new Language { Name = "Nederlands", CultureCode = "nl" };

        var keanu = new Actor {
            BirthDate = new DateOnly(1964, 9, 2),
            Translations = [
                new ActorTranslation { LanguageCode = "en", Name = "Keanu Reeves", Biography = "Canadian actor known for The Matrix." },
                new ActorTranslation { LanguageCode = "ar", Name = "كيانو ريفز", Biography = "ممثل كندي اشتهر بفيلم المصفوفة." },
                new ActorTranslation { LanguageCode = "nl", Name = "Keanu Reeves", Biography = "Canadese acteur bekend van The Matrix." }
            ]
        };

        var carrie = new Actor {
            BirthDate = new DateOnly(1967, 8, 21),
            Translations = [
                new ActorTranslation { LanguageCode = "en", Name = "Carrie-Anne Moss", Biography = "Canadian actress known for The Matrix." },
                new ActorTranslation { LanguageCode = "ar", Name = "كاري آن موس", Biography = "ممثلة كندية اشتهرت بفيلم المصفوفة." },
                new ActorTranslation { LanguageCode = "nl", Name = "Carrie-Anne Moss", Biography = "Canadese actrice bekend van The Matrix." }
            ]
        };

        var matrix = new Movie {
            ReleaseDate = new DateOnly(1999, 3, 31),
            Actors = [keanu, carrie],
            Translations = [
                new MovieTranslation { LanguageCode = "en", Title = "The Matrix", Description = "A hacker discovers the world is a simulation." },
                new MovieTranslation { LanguageCode = "ar", Title = "المصفوفة", Description = "مخترق يكتشف أن العالم محاكاة." },
                new MovieTranslation { LanguageCode = "nl", Title = "The Matrix", Description = "Een hacker ontdekt dat de wereld een simulatie is." }
            ]
        };

        var shawshank = new Movie {
            ReleaseDate = new DateOnly(1994, 9, 23),
            Translations = [
                new MovieTranslation { LanguageCode = "en", Title = "The Shawshank Redemption", Description = "Two imprisoned men bond over decades." },
                new MovieTranslation { LanguageCode = "ar", Title = "الخلاص من شاوشانك", Description = "سجينان يبنيان صداقة على مدى عقود." },
                new MovieTranslation { LanguageCode = "nl", Title = "The Shawshank Redemption", Description = "Twee gevangenen bouwen een vriendschap op." }
            ]
        };

        db.Languages.AddRange(english, arabic, dutch);
        db.Actors.AddRange(keanu, carrie);
        db.Movies.AddRange(matrix, shawshank);
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}
