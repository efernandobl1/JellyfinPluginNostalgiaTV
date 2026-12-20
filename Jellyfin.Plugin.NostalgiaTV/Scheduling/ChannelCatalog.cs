using Jellyfin.Data.Enums;
using Jellyfin.Plugin.NostalgiaTV.Configuration;
using Jellyfin.Plugin.NostalgiaTV.Sharing;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Library;
using MediaBrowser.Model.Entities;

namespace Jellyfin.Plugin.NostalgiaTV.Scheduling;

/// <summary>Resolves a channel's sources to the files currently in the Jellyfin library.</summary>
public sealed class ChannelCatalog(ILibraryManager libraryManager, LibraryMatcher matcher)
{
    public List<CatalogItem> Load(ChannelConfiguration channel)
    {
        var items = new List<CatalogItem>();
        var movies = channel.Series.Exists(source => source.IncludeMovies) ? matcher.AllMovies() : [];
        foreach (var source in channel.Series)
        {
            // Shared channels may name series this server does not have (yet).
            if (matcher.Find(source) is not { } series)
            {
                continue;
            }

            foreach (var episode in EpisodesOf(series).Where(IsPlayable))
            {
                // Episodes whose season is unknown count as regular ones.
                var special = episode.ParentIndexNumber == 0;
                var included = special
                    ? source.IncludeSpecials
                    : source.IncludeEpisodes && (source.Seasons.Count == 0 || source.Seasons.Contains(episode.ParentIndexNumber ?? -1));
                if (included)
                {
                    items.Add(Describe(episode, series.Id, special ? ProgramKind.Special : ProgramKind.Episode));
                }
            }

            if (source.IncludeMovies)
            {
                items.AddRange(LibraryMatcher.MoviesOf(source, series, movies)
                    .Where(movie => IsPlayable(movie) && !LibraryMatcher.IsExcluded(source, movie))
                    .Select(movie => Describe(movie, series.Id, ProgramKind.Movie)));
            }
        }

        foreach (var source in channel.Movies)
        {
            if (matcher.Find(source) is { } movie && IsPlayable(movie))
            {
                items.Add(Describe(movie, movie.Id, ProgramKind.Movie));
            }
        }

        return items.DistinctBy(item => item.Id).OrderBy(item => item.Id).ToList();
    }

    /// <summary>The planned programs that <paramref name="catalog"/> can air, in the order of the plan.</summary>
    public List<PlannedItem> Resolve(SharedSchedule plan, List<CatalogItem> catalog)
    {
        var playable = catalog.ToDictionary(item => item.Id);
        var episodes = new Dictionary<(int Source, int? Season, int? Episode), CatalogItem>();
        foreach (var source in plan.Programs.Where(program => program.Kind != ProgramKind.Movie).Select(program => program.Source).Distinct())
        {
            if (matcher.Find(plan.Series[source]) is not { } series)
            {
                continue;
            }

            foreach (var episode in EpisodesOf(series))
            {
                if (playable.TryGetValue(episode.Id, out var item))
                {
                    episodes.TryAdd((source, episode.ParentIndexNumber, episode.IndexNumber), item);
                }
            }
        }

        var movies = plan.Movies.Select(source => matcher.Find(source) is { } movie ? playable.GetValueOrDefault(movie.Id) : null).ToList();
        return [.. plan.Programs
            .Select(program => (Program: program, Item: program.Kind == ProgramKind.Movie
                ? movies[program.Source]
                : episodes.GetValueOrDefault((program.Source, program.Season, program.Episode))))
            .Where(entry => entry.Item is not null)
            .Select(entry => new PlannedItem(entry.Item!, entry.Program.Start, entry.Program.End, entry.Program.Cut))];
    }

    private static CatalogItem Describe(BaseItem item, Guid seriesId, ProgramKind kind) =>
        new(item.Id, seriesId, kind, TimeSpan.FromTicks(item.RunTimeTicks!.Value), Holidays.Of([item.Name, item.OriginalTitle, .. item.Tags]));

    private IReadOnlyList<BaseItem> EpisodesOf(BaseItem series) => libraryManager.GetItemList(new InternalItemsQuery
    {
        AncestorIds = [series.Id],
        IncludeItemTypes = [BaseItemKind.Episode],
        IsVirtualItem = false,
        Recursive = true
    });

    /// <summary>Discs (ISO, BDMV) and .strm links are skipped: they are not a single local file.</summary>
    private static bool IsPlayable(BaseItem item) =>
        item is Video { VideoType: VideoType.VideoFile, IsShortcut: false, IsPlaceHolder: false }
        && !string.IsNullOrEmpty(item.Path)
        && item.RunTimeTicks >= TimeSpan.TicksPerSecond;
}
