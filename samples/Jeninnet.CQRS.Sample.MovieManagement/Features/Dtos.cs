//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//
namespace Jeninnet.CQRS.Sample.MovieManagement.Features;

/// <summary>A movie projection for the API and the Blazor UI.</summary>
public sealed record MovieDto(
    Guid Id,
    DateOnly ReleaseDate,
    string Title,
    string Description,
    IReadOnlyList<ActorSummaryDto> Actors);

/// <summary>A compact actor projection embedded in a movie.</summary>
public sealed record ActorSummaryDto(Guid Id, string Name);

/// <summary>An actor projection for the API and the Blazor UI.</summary>
public sealed record ActorDto(
    Guid Id,
    DateOnly BirthDate,
    string Name,
    string Biography,
    IReadOnlyList<MovieSummaryDto> Movies);

/// <summary>A compact movie projection embedded in an actor.</summary>
public sealed record MovieSummaryDto(Guid Id, string Title);

/// <summary>A supported language projection.</summary>
public sealed record LanguageDto(Guid Id, string Name, string CultureCode, bool IsCurrent);

/// <summary>A poster file matched to a movie by title.</summary>
public sealed record PosterMatch(Guid MovieId, string Title, string PosterPath);
