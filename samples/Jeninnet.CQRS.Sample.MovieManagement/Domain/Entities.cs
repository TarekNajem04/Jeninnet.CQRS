//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//
namespace Jeninnet.CQRS.Sample.MovieManagement.Domain;

/// <summary>Base entity with a stable identifier.</summary>
public abstract class Entity {
    /// <summary>Gets or sets the entity identifier.</summary>
    public Guid Id { get; set; } = Guid.NewGuid();
}

/// <summary>A movie and its localized metadata.</summary>
public sealed class Movie : Entity {
    /// <summary>Gets or sets the release date.</summary>
    public DateOnly ReleaseDate { get; set; }

    /// <summary>Gets or sets whether the movie is soft deleted.</summary>
    public bool IsDeleted { get; set; }

    /// <summary>Gets the localized titles and descriptions.</summary>
    public List<MovieTranslation> Translations { get; set; } = [];

    /// <summary>Gets the actors associated with the movie.</summary>
    public List<Actor> Actors { get; set; } = [];
}

/// <summary>A localized movie title and description.</summary>
public sealed class MovieTranslation {
    /// <summary>Gets or sets the owning movie identifier.</summary>
    public Guid MovieId { get; set; }

    /// <summary>Gets or sets the two-letter language code.</summary>
    public string LanguageCode { get; set; } = string.Empty;

    /// <summary>Gets or sets the localized title.</summary>
    public string Title { get; set; } = string.Empty;

    /// <summary>Gets or sets the localized description.</summary>
    public string Description { get; set; } = string.Empty;
}

/// <summary>An actor and their localized metadata.</summary>
public sealed class Actor : Entity {
    /// <summary>Gets or sets the birth date.</summary>
    public DateOnly BirthDate { get; set; }

    /// <summary>Gets or sets whether the actor is soft deleted.</summary>
    public bool IsDeleted { get; set; }

    /// <summary>Gets the localized names and biographies.</summary>
    public List<ActorTranslation> Translations { get; set; } = [];

    /// <summary>Gets the movies associated with the actor.</summary>
    public List<Movie> Movies { get; set; } = [];
}

/// <summary>A localized actor name and biography.</summary>
public sealed class ActorTranslation {
    /// <summary>Gets or sets the owning actor identifier.</summary>
    public Guid ActorId { get; set; }

    /// <summary>Gets or sets the two-letter language code.</summary>
    public string LanguageCode { get; set; } = string.Empty;

    /// <summary>Gets or sets the localized name.</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>Gets or sets the localized biography.</summary>
    public string Biography { get; set; } = string.Empty;
}

/// <summary>A supported language and its current-selection flag.</summary>
public sealed class Language : Entity {
    /// <summary>Gets or sets the display name.</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>Gets or sets the BCP-47 culture code (for example <c>en</c> or <c>ar</c>).</summary>
    public string CultureCode { get; set; } = string.Empty;

    /// <summary>Gets or sets whether this language is the current default.</summary>
    public bool IsCurrent { get; set; }

    /// <summary>Gets or sets whether the language is soft deleted.</summary>
    public bool IsDeleted { get; set; }
}

/// <summary>Validation and normalization for language codes.</summary>
public static partial class LanguageCodes {
    /// <summary>Normalizes a language code to lower-case, trimmed text.</summary>
    public static string Normalize(string? value) =>
        string.IsNullOrWhiteSpace(value) ? "en" : value.Trim().ToLowerInvariant();

    /// <summary>Returns whether the value is a simple two-to-five-letter language code.</summary>
    public static bool IsValid(string? value) =>
        !string.IsNullOrWhiteSpace(value) && LanguageCodePattern().IsMatch(value.Trim());

    [GeneratedRegex("^[A-Za-z]{2,5}$", RegexOptions.CultureInvariant, 1000)]
    private static partial Regex LanguageCodePattern();
}
