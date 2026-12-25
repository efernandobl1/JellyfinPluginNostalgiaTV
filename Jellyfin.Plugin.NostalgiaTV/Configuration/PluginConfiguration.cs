using System.Text.Json.Serialization;
using MediaBrowser.Model.Plugins;

namespace Jellyfin.Plugin.NostalgiaTV.Configuration;

// Serialized as XML by the server and as JSON by the settings page: keep it to plain mutable types.
public sealed class PluginConfiguration : BasePluginConfiguration
{
    public List<ChannelConfiguration> Channels { get; set; } = [];

    /// <summary>Output height; the picture is always 16:9 and 4:3 shows get side bars.</summary>
    public int VideoHeight { get; set; } = 720;

    public int VideoBitrateKbps { get; set; } = 4000;

    /// <summary>Encode with the hardware selected in the server's playback settings.</summary>
    public bool UseHardwareEncoding { get; set; } = true;

    /// <summary>What a user watches on a channel counts as played in the library.</summary>
    public bool MarkWatched { get; set; } = true;

    /// <summary>Correct, in the whole library, the episodes whose file name tells several titles or a part. Off, because it edits metadata.</summary>
    public bool ReadEpisodeTitles { get; set; }

    /// <summary>Draw the CRT look in the picture for apps other than the web client, which draws its own.</summary>
    public bool CrtInApps { get; set; } = true;

    public bool CrtCurvature { get; set; } = true;

    public bool CrtVignette { get; set; } = true;

    /// <summary>Darkness of the lines, 0 to 100.</summary>
    public int CrtIntensity { get; set; } = 20;

    /// <summary>Separation of the lines, 1 to 10.</summary>
    public int CrtDensity { get; set; } = 1;

    /// <summary>Show what is on and what comes next when a program starts, also only in those apps.</summary>
    public bool BannerInApps { get; set; } = true;

    /// <summary>Show the logo of the channel in a corner of the picture, also only in those apps.</summary>
    public bool LogoInApps { get; set; } = true;
}

public class ChannelConfiguration
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public Guid Id { get; set; }

    public string Name { get; set; } = string.Empty;

    public int Number { get; set; }

    public bool Enabled { get; set; } = true;

    /// <summary>When a temporary channel disappears; null for all the others.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public DateTime? ExpiresUtc { get; set; }

    /// <summary>URL, path on the server or image embedded as a data URI.</summary>
    public string Logo { get; set; } = string.Empty;

    /// <summary>The file on GitHub it was imported from, to update it from there. Written by the settings page only.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Origin { get; set; }

    /// <summary>What the channel was, told to the viewer.</summary>
    public string History { get; set; } = string.Empty;

    /// <summary>When the original channel or era began: a year, a month (2005-01) or a day (2005-01-31).</summary>
    public string StartDate { get; set; } = string.Empty;

    public string EndDate { get; set; } = string.Empty;

    /// <summary>Comma separated, in order of preference; matches a track's language or title.</summary>
    public string AudioPreference { get; set; } = string.Empty;

    public List<SeriesSource> Series { get; set; } = [];

    public List<MovieSource> Movies { get; set; } = [];

    public int SpecialsPerDay { get; set; } = 2;

    /// <summary>Monday to Sunday. 0 means only the daily limit applies.</summary>
    public int SpecialsPerWeek { get; set; }

    public int SpecialsPerSeriesPerDay { get; set; } = 2;

    /// <summary>Days a special rests before it may air again among regular episodes.</summary>
    public int SpecialsRestDays { get; set; } = 14;

    public int MoviesPerDay { get; set; } = 1;

    /// <summary>Monday to Sunday. 0 means only the daily limit applies.</summary>
    public int MoviesPerWeek { get; set; }

    public int MoviesPerSeriesPerDay { get; set; } = 1;

    public int MoviesRestDays { get; set; } = 14;

    /// <summary>Nothing repeats sooner than this, as long as the channel has enough content.</summary>
    public int NoRepeatHours { get; set; } = 24;

    /// <summary>Prefer Halloween programs in October and Christmas ones in December.</summary>
    public bool SeasonalPrograms { get; set; } = true;

    /// <summary>Some seconds between two programs that tell what comes next.</summary>
    public bool AnnounceNext { get; set; } = true;
}

/// <summary>
/// A series or movie. Its library id only means something on this server; the rest identifies it on any
/// other one, and here again if the library is rebuilt.
/// </summary>
public abstract class LibrarySource
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public Guid ItemId { get; set; }

    public string Name { get; set; } = string.Empty;

    public string? OriginalTitle { get; set; }

    public int? Year { get; set; }

    public string? Tvdb { get; set; }

    public string? Tmdb { get; set; }

    public string? Imdb { get; set; }
}

public sealed class SeriesSource : LibrarySource
{
    public bool IncludeEpisodes { get; set; } = true;

    /// <summary>Empty means every regular season, including future ones.</summary>
    public List<int> Seasons { get; set; } = [];

    /// <summary>Season 0.</summary>
    public bool IncludeSpecials { get; set; }

    /// <summary>Movies of the library recognized by title as belonging to this series.</summary>
    public bool IncludeMovies { get; set; } = true;

    /// <summary>Recognized movies the channel must not air.</summary>
    public List<MovieSource> ExcludedMovies { get; set; } = [];
}

public sealed class MovieSource : LibrarySource;
