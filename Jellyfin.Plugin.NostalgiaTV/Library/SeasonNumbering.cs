using System.Collections.Concurrent;
using MediaBrowser.Controller.Entities.TV;
using MediaBrowser.Controller.Providers;

namespace Jellyfin.Plugin.NostalgiaTV.Library;

/// <param name="Title">In the language of the library; null if the database has none.</param>
internal sealed record EpisodePlace(EpisodeRange Range, string? Title);

/// <summary>Looks up a season in the database that the library uses, and remembers for a while where each file goes.</summary>
internal sealed class SeasonNumbering(IProviderManager providers)
{
    private const int MaximumEpisodes = 200;
    private static readonly TimeSpan MaximumAge = TimeSpan.FromHours(1);

    private readonly ConcurrentDictionary<(Guid Folder, int Season), Known> _known = [];

    /// <returns>By path; null if the numbers of the files cannot be improved.</returns>
    public Task<Dictionary<string, EpisodePlace>?> Find(Episode episode, int season, List<Episode> siblings, CancellationToken cancellationToken)
    {
        // Everybody in the season waits for the same answer.
        var files = string.Join('|', siblings.Select(sibling => sibling.Path).Order(StringComparer.Ordinal));
        var known = _known.AddOrUpdate(
            (episode.ParentId, season),
            _ => Create(),
            (_, old) => old.Files == files && DateTime.UtcNow - old.Utc < MaximumAge && !old.Places.Value.IsFaulted && !old.Places.Value.IsCanceled ? old : Create());
        return known.Places.Value;

        Known Create() => new(files, DateTime.UtcNow, new Lazy<Task<Dictionary<string, EpisodePlace>?>>(() => Search(episode, season, siblings, cancellationToken)));
    }

    /// <summary>Says "Episodio 5" when it does not know the title.</summary>
    public static bool IsGeneric(string title) =>
        title.StartsWith("Epis", StringComparison.OrdinalIgnoreCase) && title.Split(' ') is [_, var number] && int.TryParse(number, out _);

    private async Task<Dictionary<string, EpisodePlace>?> Search(Episode episode, int season, List<Episode> siblings, CancellationToken cancellationToken)
    {
        var entries = siblings.Select(sibling => (sibling.Path, File: EpisodeFileName.Of(sibling))).Where(entry => entry.File is not null).ToList();
        if (episode.Series is not { } series || !entries.Exists(entry => entry.File!.Part is not null || entry.File.Titles.Count > 1))
        {
            return null;
        }

        var local = await Titles(episode, series, season, episode.GetPreferredMetadataLanguage(), cancellationToken).ConfigureAwait(false);
        var english = await Titles(episode, series, season, "en", cancellationToken).ConfigureAwait(false);
        var catalog = local.Zip(english, (first, second) => (IReadOnlyList<string>)[first, second]).ToList();
        if (local.Count != english.Count || EpisodeAlignment.Align([.. entries.Select(entry => entry.File!)], catalog) is not { } ranges)
        {
            return null;
        }

        return entries.Zip(ranges).ToDictionary(pair => pair.First.Path, pair =>
        {
            var titles = pair.Second.Last > local.Count ? [] : local[(pair.Second.First - 1)..pair.Second.Last];
            return new EpisodePlace(pair.Second, titles.Count == 0 || titles.Exists(IsGeneric) ? null : string.Join(" / ", titles));
        });
    }

    private async Task<List<string>> Titles(Episode episode, Series series, int season, string language, CancellationToken cancellationToken)
    {
        List<string> titles = [];
        string? source = null;
        while (titles.Count < MaximumEpisodes)
        {
            var query = new RemoteSearchQuery<EpisodeInfo>
            {
                ItemId = episode.Id,
                SearchProviderName = source,
                SearchInfo = new EpisodeInfo
                {
                    SeriesProviderIds = new Dictionary<string, string>(series.ProviderIds, StringComparer.OrdinalIgnoreCase),
                    SeriesDisplayOrder = series.DisplayOrder,
                    ParentIndexNumber = season,
                    IndexNumber = titles.Count + 1,
                    MetadataLanguage = language,
                    MetadataCountryCode = episode.GetPreferredMetadataCountryCode()
                }
            };
            var answers = await providers.GetRemoteSearchResults<Episode, EpisodeInfo>(query, cancellationToken).ConfigureAwait(false);
            if (answers.FirstOrDefault() is not { Name.Length: > 0 } answer)
            {
                break;
            }

            // Each database has its own numbers: from here on, only the preferred one.
            source ??= answer.SearchProviderName;
            titles.Add(answer.Name);
        }

        return titles;
    }

    private sealed record Known(string Files, DateTime Utc, Lazy<Task<Dictionary<string, EpisodePlace>?>> Places);
}
