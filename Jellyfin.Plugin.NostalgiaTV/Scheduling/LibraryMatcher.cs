using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Jellyfin.Data.Enums;
using Jellyfin.Plugin.NostalgiaTV.Configuration;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Library;
using MediaBrowser.Model.Entities;

namespace Jellyfin.Plugin.NostalgiaTV.Scheduling;

/// <summary>Finds a channel's series and movies in this server's library.</summary>
public sealed partial class LibraryMatcher(ILibraryManager libraryManager)
{
    /// <summary>By library id, else by external id, else by title and year.</summary>
    public BaseItem? Find(LibrarySource source)
    {
        var kind = source is SeriesSource ? BaseItemKind.Series : BaseItemKind.Movie;
        if (source.ItemId != Guid.Empty && libraryManager.GetItemById(source.ItemId) is { } known && known.GetBaseItemKind() == kind)
        {
            return known;
        }

        var items = AllOf(kind);
        return items.FirstOrDefault(item => CompareIds(source, item) == true)
            ?? items.FirstOrDefault(item => CompareIds(source, item) is null
                && SameTitle(source.Name, source.OriginalTitle, source.Year, item.Name, item.OriginalTitle, item.ProductionYear));
    }

    public IReadOnlyList<BaseItem> AllMovies() => AllOf(BaseItemKind.Movie);

    /// <summary>Those of <paramref name="movies"/> that belong to a series, judging by their titles.</summary>
    public static IEnumerable<BaseItem> MoviesOf(SeriesSource source, BaseItem series, IEnumerable<BaseItem> movies) =>
        movies.Where(movie => IsMovieOf(
            [source.Name, source.OriginalTitle, series.Name, series.OriginalTitle],
            [movie.Name, movie.OriginalTitle]));

    public static bool IsExcluded(SeriesSource source, BaseItem movie) =>
        source.ExcludedMovies.Exists(excluded => excluded.ItemId == movie.Id || (CompareIds(excluded, movie)
            ?? SameTitle(excluded.Name, excluded.OriginalTitle, excluded.Year, movie.Name, movie.OriginalTitle, movie.ProductionYear)));

    /// <summary>
    /// "The Simpsons Movie" and "Ben 10: Secret of the Omnitrix" belong to their series. One-word titles are
    /// common words too, so "Friends with Benefits" does not belong to "Friends".
    /// </summary>
    internal static bool IsMovieOf(IEnumerable<string?> seriesTitles, IEnumerable<string?> movieTitles)
    {
        var series = seriesTitles.Select(Words).Where(words => words.Length > 0).ToList();
        return movieTitles.OfType<string>().Any(title =>
        {
            var movie = Words(title);
            var subtitle = Subtitle().Match(title);
            var main = subtitle.Success ? Words(title[..subtitle.Index]) : [];
            return series.Exists(words => words.SequenceEqual(main)
                || (movie.Length > words.Length && movie.Take(words.Length).SequenceEqual(words)
                    && (words.Length > 1 || movie.Skip(words.Length).Any(word => word is "MOVIE" or "PELICULA" or "FILM"))));
        });
    }

    /// <summary>
    /// Adds to <paramref name="source"/> what identifies the item on any server. Never removes what it already
    /// knew: the item may have no metadata, while the channel came with complete ids.
    /// </summary>
    public static void Identify(LibrarySource source, BaseItem item)
    {
        source.OriginalTitle ??= item.OriginalTitle;
        source.Year ??= item.ProductionYear;
        source.Tvdb ??= item.GetProviderId(MetadataProvider.Tvdb);
        source.Tmdb ??= item.GetProviderId(MetadataProvider.Tmdb);
        source.Imdb ??= item.GetProviderId(MetadataProvider.Imdb);
    }

    internal static bool SameTitle(string name, string? originalTitle, int? year, string otherName, string? otherOriginalTitle, int? otherYear)
    {
        // Sources disagree by a year on when some shows started.
        if (year is { } first && otherYear is { } second && Math.Abs(first - second) > 1)
        {
            return false;
        }

        string[] titles = [Normalize(name), Normalize(originalTitle)];
        return titles.Where(title => title.Length > 0).Intersect([Normalize(otherName), Normalize(otherOriginalTitle)]).Any();
    }

    /// <summary>True or false when both sides know an id of the same provider; null when ids cannot tell.</summary>
    private static bool? CompareIds(LibrarySource source, BaseItem item)
    {
        (string? Expected, MetadataProvider Provider)[] ids =
            [(source.Tvdb, MetadataProvider.Tvdb), (source.Tmdb, MetadataProvider.Tmdb), (source.Imdb, MetadataProvider.Imdb)];
        var comparisons = ids.Select(id => (id.Expected, Actual: item.GetProviderId(id.Provider)))
            .Where(id => !string.IsNullOrEmpty(id.Expected) && !string.IsNullOrEmpty(id.Actual))
            .Select(id => string.Equals(id.Expected, id.Actual, StringComparison.OrdinalIgnoreCase)).ToList();
        return comparisons.Count == 0 ? null : comparisons.Contains(true);
    }

    private IReadOnlyList<BaseItem> AllOf(BaseItemKind kind) =>
        libraryManager.GetItemList(new InternalItemsQuery { IncludeItemTypes = [kind], IsVirtualItem = false, Recursive = true });

    /// <summary>Ignores case, accents, punctuation and a trailing year: "Pokémon (1997)" equals "pokemon".</summary>
    internal static string Normalize(string? title) =>
        string.Concat(WithoutAccents(title).Where(char.IsLetterOrDigit)).ToUpperInvariant();

    /// <summary>The same, word by word and without a leading article.</summary>
    private static string[] Words(string? title)
    {
        var words = Separators().Split(WithoutAccents(title).ToUpperInvariant()).Where(word => word.Length > 0).ToArray();
        return words is ["LOS" or "LAS" or "EL" or "LA" or "THE", _, ..] ? words[1..] : words;
    }

    private static string WithoutAccents(string? title) =>
        string.Concat(TrailingYear().Replace(title ?? string.Empty, string.Empty).Normalize(NormalizationForm.FormD)
            .Where(character => CharUnicodeInfo.GetUnicodeCategory(character) != UnicodeCategory.NonSpacingMark));

    [GeneratedRegex(@"[^\p{L}\p{N}]+")]
    private static partial Regex Separators();

    [GeneratedRegex(@":|\s[-–—]\s")]
    private static partial Regex Subtitle();

    [GeneratedRegex(@"\s*\(\d{4}\)\s*$")]
    private static partial Regex TrailingYear();
}
