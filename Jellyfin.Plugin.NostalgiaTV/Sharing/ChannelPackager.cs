using System.Text.Json;
using System.Text.RegularExpressions;
using Jellyfin.Data.Enums;
using Jellyfin.Plugin.NostalgiaTV.Configuration;
using Jellyfin.Plugin.NostalgiaTV.Scheduling;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Entities.TV;
using MediaBrowser.Controller.Library;

namespace Jellyfin.Plugin.NostalgiaTV.Sharing;

/// <summary>The file people share: channels that name their series and movies in a portable way.</summary>
public sealed class ChannelPackage
{
    public const string CurrentFormat = "nostalgiatv-channels";
    public const int CurrentVersion = 1;

    public string Format { get; set; } = string.Empty;

    public int Version { get; set; }

    public List<SharedChannel> Channels { get; set; } = [];
}

/// <summary>A channel and, if it was on air, its next week.</summary>
public sealed class SharedChannel : ChannelConfiguration
{
    public List<SharedProgram> Schedule { get; set; } = [];
}

/// <summary>Whether this server has something a channel needs, in the order the channel lists it.</summary>
/// <param name="ItemId">The item found, which the channel may not know yet; null if there is none.</param>
/// <param name="Seasons">Season numbers with files; 0 is the specials. Null for movies.</param>
/// <param name="Movies">Movies recognized as belonging to the series, also those the channel excludes.</param>
public sealed record SourceStatus(bool Found, Guid? ItemId = null, List<int>? Seasons = null, List<RelatedMovie>? Movies = null);

public sealed record RelatedMovie(MovieSource Source, bool Excluded);

public sealed record ChannelStatus(List<SourceStatus> Series, List<SourceStatus> Movies);

public sealed partial class ChannelPackager(LibraryMatcher matcher, ScheduleService schedules, ILibraryManager libraryManager)
{
    private const int MaximumChannels = 200;
    private const int MaximumSources = 1000;
    private const int MaximumPrograms = 10000;

    public ChannelPackage Export(IEnumerable<ChannelConfiguration> channels)
    {
        // Work on a copy: the originals are the live configuration.
        var copy = JsonSerializer.Deserialize<List<SharedChannel>>(JsonSerializer.Serialize(channels))!;
        var movies = matcher.AllMovies();
        foreach (var channel in copy)
        {
            NameRelatedMovies(channel, movies);
            channel.Schedule = ScheduleOf(channel);
            channel.Id = Guid.Empty;
            channel.Origin = null;
            channel.ExpiresUtc = null;
            channel.Logo = ChannelLogo.ToPortable(channel.Logo);
            foreach (var source in SourcesOf(channel))
            {
                if (matcher.Find(source) is { } item)
                {
                    LibraryMatcher.Identify(source, item);
                }

                source.ItemId = Guid.Empty;
            }
        }

        return new ChannelPackage { Format = ChannelPackage.CurrentFormat, Version = ChannelPackage.CurrentVersion, Channels = copy };
    }

    /// <summary>Checks a package written by somebody else and links it to this library. The caller decides whether to keep the channels.</summary>
    /// <exception cref="InvalidDataException">The package is not usable.</exception>
    public List<ChannelConfiguration> Import(ChannelPackage package)
    {
        if (package.Format != ChannelPackage.CurrentFormat)
        {
            throw new InvalidDataException("El archivo no es una exportación de canales de NostalgiaTV.");
        }

        if (package.Version != ChannelPackage.CurrentVersion)
        {
            throw new InvalidDataException("El archivo se creó con una versión incompatible de NostalgiaTV.");
        }

        if (package.Channels.Count > MaximumChannels || package.Channels.Any(channel => SourcesOf(channel).Count() > MaximumSources))
        {
            throw new InvalidDataException("El archivo contiene demasiados canales o series.");
        }

        foreach (var channel in package.Channels)
        {
            channel.Id = Guid.NewGuid();
            channel.Origin = null; // Whoever wrote the file does not choose from where it is updated.
            channel.ExpiresUtc = null;
            channel.Name = Clean(channel.Name) ?? "Canal importado";
            channel.AudioPreference = Clean(channel.AudioPreference) ?? string.Empty;
            // Never a path: it would let the file read images of this server.
            channel.Logo = ChannelLogo.IsWebAddress(channel.Logo) || ChannelLogo.IsEmbedded(channel.Logo) ? ChannelLogo.ToPortable(channel.Logo) : string.Empty;
            channel.Number = Math.Clamp(channel.Number, 1, 99999);
            channel.History = Clean(channel.History, 4000) ?? string.Empty;
            channel.StartDate = PartialDate().IsMatch(channel.StartDate ?? string.Empty) ? channel.StartDate! : string.Empty;
            channel.EndDate = PartialDate().IsMatch(channel.EndDate ?? string.Empty) ? channel.EndDate! : string.Empty;
            channel.SpecialsPerDay = Math.Clamp(channel.SpecialsPerDay, 0, 48);
            channel.SpecialsPerWeek = Math.Clamp(channel.SpecialsPerWeek, 0, 336);
            channel.SpecialsPerSeriesPerDay = Math.Clamp(channel.SpecialsPerSeriesPerDay, 1, 48);
            channel.SpecialsRestDays = Math.Clamp(channel.SpecialsRestDays, 0, 365);
            channel.MoviesPerDay = Math.Clamp(channel.MoviesPerDay, 0, 12);
            channel.MoviesPerWeek = Math.Clamp(channel.MoviesPerWeek, 0, 84);
            channel.MoviesPerSeriesPerDay = Math.Clamp(channel.MoviesPerSeriesPerDay, 1, 12);
            channel.MoviesRestDays = Math.Clamp(channel.MoviesRestDays, 0, 365);
            channel.NoRepeatHours = Math.Clamp(channel.NoRepeatHours, 0, 168);
            foreach (var source in SourcesOf(channel))
            {
                source.ItemId = Guid.Empty;
                source.Name = Clean(source.Name) ?? Clean(source.OriginalTitle) ?? throw new InvalidDataException("Hay una serie o película sin nombre.");
                source.OriginalTitle = Clean(source.OriginalTitle);
                source.Tvdb = Number().IsMatch(source.Tvdb ?? string.Empty) ? source.Tvdb : null;
                source.Tmdb = Number().IsMatch(source.Tmdb ?? string.Empty) ? source.Tmdb : null;
                source.Imdb = ImdbId().IsMatch(source.Imdb ?? string.Empty) ? source.Imdb : null;
                source.ItemId = matcher.Find(source)?.Id ?? Guid.Empty;
            }

            foreach (var series in channel.Series)
            {
                series.Seasons = [.. series.Seasons.Where(season => season > 0).Distinct().Order()];
            }

            // Kept apart from the settings. If the channel is never saved, the next save discards it.
            if (Validate(channel) is { Count: > 0 } programs)
            {
                schedules.Adopt(channel.Id, new SharedSchedule { Series = channel.Series, Movies = channel.Movies, Programs = programs });
            }
        }

        return [.. package.Channels];
    }

    private static IEnumerable<LibrarySource> SourcesOf(ChannelConfiguration channel) =>
        channel.Series.Concat<LibrarySource>(channel.Movies).Concat(channel.Series.SelectMany(series => series.ExcludedMovies));

    /// <summary>Lists the movies the channel takes from its series, so that whoever imports it knows which ones to get.</summary>
    private void NameRelatedMovies(ChannelConfiguration channel, IReadOnlyList<BaseItem> movies)
    {
        var listed = channel.Movies.Select(source => matcher.Find(source)?.Id).ToHashSet();
        foreach (var source in channel.Series.Where(source => source.IncludeMovies))
        {
            if (matcher.Find(source) is { } series)
            {
                channel.Movies.AddRange(LibraryMatcher.MoviesOf(source, series, movies)
                    .Where(movie => !LibraryMatcher.IsExcluded(source, movie) && listed.Add(movie.Id)).Select(Describe));
            }
        }
    }

    private static MovieSource Describe(BaseItem movie)
    {
        var source = new MovieSource { ItemId = movie.Id, Name = movie.Name };
        LibraryMatcher.Identify(source, movie);
        return source;
    }

    /// <summary>The next 7 days of a channel that is already saved; empty for any other.</summary>
    private List<SharedProgram> ScheduleOf(ChannelConfiguration channel)
    {
        if (Plugin.Instance.Configuration.Channels.Find(other => other.Id == channel.Id) is not { } onAir)
        {
            return [];
        }

        var series = Positions(channel.Series);
        var movies = Positions(channel.Movies);
        var now = DateTime.UtcNow;
        var programs = new List<SharedProgram>();
        foreach (var program in schedules.GetPrograms(onAir, now, now + SharedSchedule.Length))
        {
            var isMovie = program.Kind == ProgramKind.Movie;
            var episode = isMovie ? null : libraryManager.GetItemById(program.ItemId) as Episode;
            if ((isMovie ? movies : series).TryGetValue(isMovie ? program.ItemId : program.SeriesId, out var source) && (isMovie || episode?.IndexNumber is not null))
            {
                programs.Add(new SharedProgram(WallClock(program.StartUtc), WallClock(program.EndUtc), program.Kind, source, episode?.ParentIndexNumber, episode?.IndexNumber));
            }
        }

        return programs;

        static DateTime WallClock(DateTime utc) => DateTime.SpecifyKind(TimeZoneInfo.ConvertTimeFromUtc(utc, TimeZoneInfo.Local), DateTimeKind.Unspecified);
    }

    private Dictionary<Guid, int> Positions(IReadOnlyList<LibrarySource> sources)
    {
        var positions = new Dictionary<Guid, int>();
        for (var index = 0; index < sources.Count; index++)
        {
            if (matcher.Find(sources[index]) is { } item)
            {
                positions.TryAdd(item.Id, index);
            }
        }

        return positions;
    }

    internal static List<SharedProgram> Validate(SharedChannel channel)
    {
        if (channel.Schedule.Count > MaximumPrograms)
        {
            throw new InvalidDataException("El archivo contiene demasiada programación.");
        }

        var programs = channel.Schedule
            .Select(program => program with { Start = DateTime.SpecifyKind(program.Start, DateTimeKind.Unspecified), End = DateTime.SpecifyKind(program.End, DateTimeKind.Unspecified) })
            .Where(program => Enum.IsDefined(program.Kind)
                && program.Source >= 0 && program.Source < (program.Kind == ProgramKind.Movie ? channel.Movies.Count : channel.Series.Count)
                && program.Start.Year is > 2000 and < 3000
                && program.End > program.Start && program.End - program.Start <= TimeSpan.FromDays(1))
            .OrderBy(program => program.Start).ToList();

        // Only one week fits: each program is moved to its next weekday.
        return [.. programs.TakeWhile(program => program.Start < programs[0].Start + SharedSchedule.Length)];
    }

    public ChannelStatus Check(ChannelConfiguration channel)
    {
        var movies = matcher.AllMovies();
        return new(
            [.. channel.Series.Select(source => matcher.Find(source) is { } series
                ? new SourceStatus(true, series.Id, SeasonsOf(series), [.. LibraryMatcher.MoviesOf(source, series, movies)
                    .Select(movie => new RelatedMovie(Describe(movie), LibraryMatcher.IsExcluded(source, movie)))])
                : new SourceStatus(false, null, [], []))],
            [.. channel.Movies.Select(source => matcher.Find(source) is { } movie ? new SourceStatus(true, movie.Id) : new SourceStatus(false))]);
    }

    private List<int> SeasonsOf(BaseItem series) =>
        [.. libraryManager.GetItemList(new InternalItemsQuery
        {
            AncestorIds = [series.Id],
            IncludeItemTypes = [BaseItemKind.Episode],
            IsVirtualItem = false,
            Recursive = true
        }).Select(episode => episode.ParentIndexNumber).OfType<int>().Distinct().Order()];

    private static string? Clean(string? text, int length = 200)
    {
        var clean = string.Concat((text ?? string.Empty).Where(character => !char.IsControl(character) || character == '\n')).Trim();
        return clean.Length == 0 ? null : clean[..Math.Min(clean.Length, length)];
    }

    [GeneratedRegex(@"^\d{4}(-\d{2}(-\d{2})?)?$")]
    private static partial Regex PartialDate();

    [GeneratedRegex(@"^\d{1,12}$")]
    private static partial Regex Number();

    [GeneratedRegex(@"^tt\d{1,12}$")]
    private static partial Regex ImdbId();
}
