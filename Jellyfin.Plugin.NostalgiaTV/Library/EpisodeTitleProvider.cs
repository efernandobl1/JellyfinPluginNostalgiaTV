using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Entities.TV;
using MediaBrowser.Controller.Library;
using MediaBrowser.Controller.Providers;
using MediaBrowser.Model.Entities;
using MediaBrowser.Model.IO;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.NostalgiaTV.Library;

/// <summary>
/// Completes what Jellyfin knows about episodes with several stories, from the name of the file. Runs after the
/// other metadata providers, so that whatever they know better stays. Jellyfin finds this class by itself.
/// </summary>
public sealed class EpisodeTitleProvider(IProviderManager providerManager, IFileSystem fileSystem, ILogger<EpisodeTitleProvider> logger)
    : ICustomMetadataProvider<Episode>, IHasItemChangeMonitor
{
    /// <summary>Between the end of a refresh and what it saves.</summary>
    private static readonly TimeSpan SaveTime = TimeSpan.FromMinutes(5);

    private readonly SeasonNumbering _numbering = new(providerManager);

    public string Name => "NostalgiaTV";

    /// <summary>Makes a library scan also visit the episodes that were already there.</summary>
    public bool HasChanged(BaseItem item, IDirectoryService directoryService) =>
        item is Episode episode
        && IsWanted(episode)
        && (episode.DateLastRefreshed == default || episode.DateLastSaved - episode.DateLastRefreshed < SaveTime) // Otherwise somebody may have edited it.
        && (ChangesFor(episode).Any || IsMisread(episode));

    public async Task<ItemUpdateType> FetchAsync(Episode item, MetadataRefreshOptions options, CancellationToken cancellationToken)
    {
        if (!IsWanted(item))
        {
            return ItemUpdateType.None;
        }

        var numbered = item.IndexNumber is not null;
        item.ParentIndexNumber ??= item.Season?.IndexNumber;
        var moved = await Renumber(item, cancellationToken).ConfigureAwait(false);
        var changes = ChangesFor(item);
        item.Name = changes.Name ?? item.Name;
        item.ForcedSortName = changes.SortName ?? item.ForcedSortName;
        item.IndexNumber = changes.Number ?? item.IndexNumber;
        var overview = item.IndexNumberEnd is null ? item.Overview : TidyOverview(item.Overview);
        var tidied = overview != item.Overview;
        item.Overview = overview;
        if (moved || (!numbered && item.IndexNumber is not null))
        {
            // The other providers have just searched with the wrong number, or without any.
            Refresh(item, replaceImages: moved);
        }

        return moved || tidied || changes.Any ? ItemUpdateType.MetadataEdit : ItemUpdateType.None;
    }

    internal static EpisodeChanges ChangesFor(Episode item)
    {
        if (EpisodeFileName.Of(item) is not { } file)
        {
            return default;
        }

        var fileName = Path.GetFileNameWithoutExtension(item.Path);
        var name = item.LockedFields.Contains(MetadataField.Name) ? item.Name : file.Improve(item.Name ?? fileName, fileName);

        // Both halves may have the same number, and by title the second could come first.
        var sortName = file.Part is { } part ? $"{item.ParentIndexNumber ?? 0:000} - {item.IndexNumber ?? file.Number:0000} - {part}" : null;
        return new EpisodeChanges(
            name == item.Name ? null : name,
            sortName == item.ForcedSortName ? null : sortName,
            item.IndexNumber is null ? file.Number : null);
    }

    /// <summary>Jellyfin joins the descriptions of all the stories with a slash, also those that are missing.</summary>
    internal static string? TidyOverview(string? overview) => overview?.Trim(' ', '/') is { Length: > 0 } text ? text : null;

    private static bool IsWanted(Episode item) =>
        Plugin.Instance.Configuration.ReadEpisodeTitles && !item.IsLocked && !string.IsNullOrEmpty(item.Path);

    /// <summary>Moves the episode to the numbers its stories have online, and forgets what belonged to the old number.</summary>
    private async Task<bool> Renumber(Episode item, CancellationToken cancellationToken)
    {
        if (item.ParentIndexNumber is not > 0 || item.GetParent() is not Folder folder)
        {
            return false;
        }

        var season = item.ParentIndexNumber.Value;
        var siblings = folder.Children.OfType<Episode>().Where(other => !string.IsNullOrEmpty(other.Path) && (other.ParentIndexNumber ?? season) == season).ToList();
        Dictionary<string, EpisodePlace>? places;
        try
        {
            places = await _numbering.Find(item, season, siblings, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception error) when (error is not OperationCanceledException)
        {
            logger.LogWarning(error, "Could not compare season {Season} of {Series} with the online database", season, item.SeriesName);
            return false;
        }

        if (places is null || !places.TryGetValue(item.Path, out var place))
        {
            if (!IsMisread(item))
            {
                return false;
            }

            var number = EpisodeFileName.Of(item)!.Number;
            Move(item, new EpisodePlace(new EpisodeRange(number, number), null));
            return true;
        }

        if (IsAt(item, place))
        {
            return false;
        }

        // The others were right for a scan that looks only at their titles, but not anymore.
        foreach (var other in siblings.Where(other => other.Id != item.Id && other.DateLastRefreshed != default && !other.IsLocked
            && places.TryGetValue(other.Path, out var otherPlace) && !IsAt(other, otherPlace)))
        {
            Refresh(other, replaceImages: false);
        }

        Move(item, place);
        return true;
    }

    private void Move(Episode item, EpisodePlace place)
    {
        logger.LogInformation("{File} becomes episodes {First} to {Last}", Path.GetFileName(item.Path), place.Range.First, place.Range.Last);
        item.IndexNumber = place.Range.First;
        item.IndexNumberEnd = place.Range.Last > place.Range.First ? place.Range.Last : null;
        if (!item.LockedFields.Contains(MetadataField.Name))
        {
            var part = EpisodeFileName.Of(item)?.Part;
            item.Name = place.Title is null ? Path.GetFileNameWithoutExtension(item.Path) : part is null ? place.Title : $"{place.Title} ({part})";
        }

        if (!item.LockedFields.Contains(MetadataField.Overview))
        {
            item.Overview = null;
        }

        item.PremiereDate = null;
        item.ProductionYear = null;
        item.CommunityRating = null;
        item.ProviderIds = [];
    }

    private static bool IsMisread(Episode item) => item.IndexNumber is { } number && EpisodeFileName.Of(item)?.IsMisread(number) == true;

    private static bool IsAt(Episode item, EpisodePlace place) =>
        item.IndexNumber == place.Range.First && (item.IndexNumberEnd ?? item.IndexNumber) == place.Range.Last;

    private void Refresh(Episode item, bool replaceImages) => providerManager.QueueRefresh(
        item.Id,
        new MetadataRefreshOptions(new DirectoryService(fileSystem))
        {
            MetadataRefreshMode = MetadataRefreshMode.FullRefresh,
            ImageRefreshMode = MetadataRefreshMode.FullRefresh,
            ReplaceAllImages = replaceImages
        },
        RefreshPriority.Normal);
}

/// <summary>What is null stays as it is.</summary>
internal readonly record struct EpisodeChanges(string? Name, string? SortName, int? Number)
{
    public bool Any => Name is not null || SortName is not null || Number is not null;
}
