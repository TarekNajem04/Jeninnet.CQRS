//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//
namespace Jeninnet.CQRS.Sample.MovieManagement;

/// <summary>Resolves localized UI text for the current request or circuit.</summary>
public sealed class UiText(IMessageLocalizer localizer, CultureState culture) {
    /// <summary>Gets the localized text for a message key, falling back to the key.</summary>
    public async Task<string> GetAsync(string key, CancellationToken cancellationToken = default) {
        var message = await localizer.LocalizeAsync(key, new Dictionary<string, object?>(), culture.Culture, cancellationToken).ConfigureAwait(false);

        return message ?? key;
    }
}

/// <summary>Holds the culture selected for the current request or Blazor circuit.</summary>
public sealed class CultureState {
    /// <summary>Gets or sets the active culture.</summary>
    public CultureInfo Culture { get; set; } = CultureInfo.GetCultureInfo("en");
}
