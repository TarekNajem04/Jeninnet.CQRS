//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//
namespace Jeninnet.CQRS.Sample.MovieManagement.Features.Posters;

/// <summary>Scans a poster folder and matches image file names to movie titles.</summary>
public sealed record ScanMoviePostersQuery(string RootPath, string? LanguageCode = null) : IQuery<IReadOnlyList<PosterMatch>>;

/// <summary>Matches poster files to movies with the Jeninnet.FileQuery engine.</summary>
public sealed class ScanMoviePostersQueryHandler(IDbContextFactory<MovieDbContext> factory) : IQueryHandler<ScanMoviePostersQuery, IReadOnlyList<PosterMatch>> {
    private static readonly string[] _posterPatterns = ["**/*.jpg", "**/*.jpeg", "**/*.png", "**/*.webp"];

    /// <inheritdoc />
    public async Task<IReadOnlyList<PosterMatch>> HandleAsync(ScanMoviePostersQuery query, CancellationToken cancellationToken) {
        ArgumentNullException.ThrowIfNull(query);

        if(string.IsNullOrWhiteSpace(query.RootPath) || !Directory.Exists(query.RootPath)) {
            return [];
        }

        var files = FileQueryEngine.From(Path.GetFullPath(query.RootPath))
                                   .UsingGlob()
                                   .Where(PatternKind.Glob, _posterPatterns)
                                   .Execute(cancellationToken)
                                   .ToArray();

        if(files.Length == 0) {
            return [];
        }

        await using var db = await factory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        var language = await Movies.GetMoviesQueryHandler.ResolveLanguageAsync(db, query.LanguageCode, cancellationToken).ConfigureAwait(false);
        var movies = await db.Movies.AsNoTracking()
                                    .Include(static item => item.Translations)
                                    .Where(static item => !item.IsDeleted)
                                    .ToListAsync(cancellationToken)
                                    .ConfigureAwait(false);

        var matches = new List<PosterMatch>();

        foreach(var file in files) {
            var stem = Path.GetFileNameWithoutExtension(file);
            var normalizedStem = Normalize(stem);
            var movie = movies.FirstOrDefault(item => item.Translations.Any(translation => string.Equals(Normalize(translation.Title), normalizedStem, StringComparison.Ordinal)));

            if(movie is not null) {
                matches.Add(new PosterMatch(movie.Id, MovieProjection.ToDto(movie, language).Title, file));
            }
        }

        return matches;
    }

    private static string Normalize(string value) {
        var buffer = new char[value.Length];
        var length = 0;

        foreach(var character in value) {
            if(char.IsLetterOrDigit(character)) {
                buffer[length++] = char.ToLowerInvariant(character);
            }
        }

        return new string(buffer, 0, length);
    }
}
