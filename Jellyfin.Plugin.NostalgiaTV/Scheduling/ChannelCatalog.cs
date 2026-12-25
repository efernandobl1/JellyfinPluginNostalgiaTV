using System.Collections.Concurrent;
using System.Text.Json;
using Jellyfin.Data.Enums;
using Jellyfin.Plugin.NostalgiaTV.Configuration;
using Jellyfin.Plugin.NostalgiaTV.Sharing;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Entities.Movies;
using MediaBrowser.Controller.Entities.TV;
using MediaBrowser.Controller.Library;
using MediaBrowser.Model.Entities;

namespace Jellyfin.Plugin.NostalgiaTV.Scheduling;

/// <summary>Resolves a channel's sources to the files currently in the Jellyfin library.</summary>
public sealed class ChannelCatalog
{
    /// <summary>In case the library ever changes without telling.</summary>
    private static readonly TimeSpan MaximumAge = TimeSpan.FromHours(1);

    private readonly ILibraryManager _libraryManager;
    private readonly LibraryMatcher _matcher;
    private readonly ConcurrentDictionary<Guid, Known> _known = [];
    private int _libraryVersion;

    public ChannelCatalog(ILibraryManager libraryManager, LibraryMatcher matcher)
    {
        _libraryManager = libraryManager;
        _matcher = matcher;
        libraryManager.ItemAdded += OnLibraryChanged;
        libraryManager.ItemUpdated += OnLibraryChanged;
        libraryManager.ItemRemoved += OnLibraryChanged;
    }

    /// <summary>Remembers the answer until the library or the channel's sources change: finding it takes a query per series.</summary>
    public List<CatalogItem> Load(ChannelConfiguration channel)
    {
        // Read before the library, so that a change in the meantime is not missed.
        var version = Volatile.Read(ref _libraryVersion);
        var sources = JsonSerializer.Serialize(new { channel.Series, channel.Movies });
        if (_known.TryGetValue(channel.Id, out var known) && known.LibraryVersion == version && known.Sources == sources
            && DateTime.UtcNow - known.ReadUtc < MaximumAge)
        {
            return known.Items;
        }

        var items = Read(channel);
        _known[channel.Id] = new Known(version, sources, DateTime.UtcNow, items);
        return items;
    }

    /// <summary>Regular episodes only: neither specials nor movies.</summary>
    public static SeriesSource OnlyEpisodesOf(BaseItem series) => new() { ItemId = series.Id, Name = series.Name, IncludeMovies = false };

    public List<CatalogItem> EpisodesOf(Series series) => Read(new ChannelConfiguration { Series = [OnlyEpisodesOf(series)] });

    private List<CatalogItem> Read(ChannelConfiguration channel)
    {
        var items = new List<CatalogItem>();
        var movies = channel.Series.Exists(source => source.IncludeMovies) ? _matcher.AllMovies() : [];
        foreach (var source in channel.Series)
        {
            // Shared channels may name series this server does not have (yet).
            if (_matcher.Find(source) is not { } series)
            {
                continue;
            }

            foreach (var episode in FilesOf(series).Where(IsPlayable))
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
            if (_matcher.Find(source) is { } movie && IsPlayable(movie))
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
            if (_matcher.Find(plan.Series[source]) is not { } series)
            {
                continue;
            }

            foreach (var episode in FilesOf(series))
            {
                if (playable.TryGetValue(episode.Id, out var item))
                {
                    episodes.TryAdd((source, episode.ParentIndexNumber, episode.IndexNumber), item);
                }
            }
        }

        var movies = plan.Movies.Select(source => _matcher.Find(source) is { } movie ? playable.GetValueOrDefault(movie.Id) : null).ToList();
        return [.. plan.Programs
            .Select(program => (Program: program, Item: program.Kind == ProgramKind.Movie
                ? movies[program.Source]
                : episodes.GetValueOrDefault((program.Source, program.Season, program.Episode))))
            .Where(entry => entry.Item is not null)
            .Select(entry => new PlannedItem(entry.Item!, entry.Program.Start, entry.Program.End, entry.Program.Cut))];
    }

    /// <summary>The guide also lives in the library, and would discard everything each time it is refreshed.</summary>
    private void OnLibraryChanged(object? sender, ItemChangeEventArgs change)
    {
        if (change.Item is Series or Season or Episode or Movie)
        {
            Interlocked.Increment(ref _libraryVersion);
        }
    }

    private static CatalogItem Describe(BaseItem item, Guid seriesId, ProgramKind kind) =>
        new(item.Id, seriesId, kind, TimeSpan.FromTicks(item.RunTimeTicks!.Value), Holidays.Of([item.Name, item.OriginalTitle, .. item.Tags]));

    private IReadOnlyList<BaseItem> FilesOf(BaseItem series) => _libraryManager.GetItemList(new InternalItemsQuery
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

    private sealed record Known(int LibraryVersion, string Sources, DateTime ReadUtc, List<CatalogItem> Items);
}
