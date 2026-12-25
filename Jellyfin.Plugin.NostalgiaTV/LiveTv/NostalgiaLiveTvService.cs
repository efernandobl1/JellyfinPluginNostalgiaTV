using System.Globalization;
using Jellyfin.Data.Enums;
using Jellyfin.Plugin.NostalgiaTV.Configuration;
using Jellyfin.Plugin.NostalgiaTV.Scheduling;
using Jellyfin.Plugin.NostalgiaTV.Sharing;
using Jellyfin.Plugin.NostalgiaTV.Streaming;
using MediaBrowser.Common.Configuration;
using MediaBrowser.Common.Extensions;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Entities.TV;
using MediaBrowser.Controller.Library;
using MediaBrowser.Controller.LiveTv;
using MediaBrowser.Model.Dto;
using MediaBrowser.Model.Entities;
using MediaBrowser.Model.LiveTv;

namespace Jellyfin.Plugin.NostalgiaTV.LiveTv;

/// <summary>Exposes the channels in Jellyfin's own Live TV section, next to any real tuner.</summary>
public sealed class NostalgiaLiveTvService(ScheduleService schedules, ChannelStreamFactory streams, ILibraryManager libraryManager, IApplicationPaths paths)
    : ILiveTvService, ISupportsDirectStreamProvider
{
    public string Name => "NostalgiaTV";

    public string HomePageUrl => "https://github.com/efernandobl1/JellyfinPluginNostalgiaTV";

    public Task<IEnumerable<ChannelInfo>> GetChannelsAsync(CancellationToken cancellationToken) =>
        Task.FromResult(Plugin.Instance.Configuration.Channels.Where(channel => channel.Enabled).Select(channel =>
        {
            var logoIsUrl = ChannelLogo.IsWebAddress(channel.Logo);
            var logoFile = ChannelLogo.IsEmbedded(channel.Logo)
                ? ChannelLogo.ToFile(channel.Logo, Path.Combine(paths.DataPath, "nostalgiatv", "logos"))
                : channel.Logo;
            return new ChannelInfo
            {
                Id = ChannelKey(channel.Id),
                Name = channel.Name,
                Number = channel.Number.ToString(CultureInfo.InvariantCulture),
                ChannelType = ChannelType.TV,
                ImageUrl = logoIsUrl ? channel.Logo : null,
                ImagePath = !logoIsUrl && File.Exists(logoFile) ? logoFile : null
            };
        }));

    public Task<IEnumerable<ProgramInfo>> GetProgramsAsync(string channelId, DateTime startDateUtc, DateTime endDateUtc, CancellationToken cancellationToken)
    {
        var channel = FindChannel(channelId);
        return Task.FromResult<IEnumerable<ProgramInfo>>(schedules.GetPrograms(channel, startDateUtc, endDateUtc)
            .Select(program => (Program: program, Item: libraryManager.GetItemById(program.ItemId)))
            .Where(entry => entry.Item is not null)
            .Select(entry => ToProgramInfo(channelId, entry.Program, entry.Item!)).ToList());
    }

    public Task<List<MediaSourceInfo>> GetChannelStreamMediaSources(string channelId, CancellationToken cancellationToken) =>
        Task.FromResult<List<MediaSourceInfo>>([streams.CreateMediaSource(FindChannel(channelId), streams.LookForCurrentApp())]);

    public async Task<ILiveStream> GetChannelStreamWithDirectStreamProvider(
        string channelId,
        string streamId,
        List<ILiveStream> currentLiveStreams,
        CancellationToken cancellationToken)
    {
        // Everyone watching a channel shares one encoder, like viewers of a real broadcast, unless their apps need different pictures.
        var channel = FindChannel(channelId);
        var look = streams.LookForCurrentApp();
        var sourceId = ChannelStreamFactory.SourceId(channel.Id, look);
        var shared = currentLiveStreams.OfType<ChannelStream>()
            .FirstOrDefault(stream => stream.OriginalStreamId == sourceId && stream.EnableStreamSharing);
        if (shared is not null)
        {
            shared.ConsumerCount++;
            return shared;
        }

        var opened = streams.Create(channel, look);
        try
        {
            await opened.Open(cancellationToken).ConfigureAwait(false);
            return opened;
        }
        catch
        {
            await opened.Close().ConfigureAwait(false);
            throw;
        }
    }

    public Task<MediaSourceInfo> GetChannelStream(string channelId, string streamId, CancellationToken cancellationToken) =>
        throw new NotSupportedException("Streams are opened through ISupportsDirectStreamProvider.");

    public Task CloseLiveStream(string id, CancellationToken cancellationToken) => Task.CompletedTask;

    public Task ResetTuner(string id, CancellationToken cancellationToken) => Task.CompletedTask;

    // Recording is pointless here: every program is already a file in the library.
    public Task<IEnumerable<TimerInfo>> GetTimersAsync(CancellationToken cancellationToken) => Task.FromResult<IEnumerable<TimerInfo>>([]);

    public Task<IEnumerable<SeriesTimerInfo>> GetSeriesTimersAsync(CancellationToken cancellationToken) => Task.FromResult<IEnumerable<SeriesTimerInfo>>([]);

    public Task<SeriesTimerInfo> GetNewTimerDefaultsAsync(CancellationToken cancellationToken, ProgramInfo? program = null) => Task.FromResult(new SeriesTimerInfo());

    public Task CreateTimerAsync(TimerInfo info, CancellationToken cancellationToken) => throw RecordingNotSupported();

    public Task CreateSeriesTimerAsync(SeriesTimerInfo info, CancellationToken cancellationToken) => throw RecordingNotSupported();

    public Task UpdateTimerAsync(TimerInfo updatedTimer, CancellationToken cancellationToken) => throw RecordingNotSupported();

    public Task UpdateSeriesTimerAsync(SeriesTimerInfo info, CancellationToken cancellationToken) => throw RecordingNotSupported();

    public Task CancelTimerAsync(string timerId, CancellationToken cancellationToken) => throw RecordingNotSupported();

    public Task CancelSeriesTimerAsync(string timerId, CancellationToken cancellationToken) => throw RecordingNotSupported();

    internal static string ChannelKey(Guid id) => id.ToString("N");

    internal static bool IsOurs(LiveTvChannel item) =>
        Plugin.Instance.Configuration.Channels.Any(channel => ChannelKey(channel.Id) == item.ExternalId);

    /// <summary>The channel as Jellyfin lists it; null until the guide has been refreshed.</summary>
    internal static LiveTvChannel? FindItem(ILibraryManager libraryManager, Guid channelId) =>
        FindItems(libraryManager)[ChannelKey(channelId)].FirstOrDefault();

    /// <summary>All of them in a single query, by <see cref="ChannelKey"/>.</summary>
    internal static ILookup<string, LiveTvChannel> FindItems(ILibraryManager libraryManager) =>
        libraryManager.GetItemList(new InternalItemsQuery { IncludeItemTypes = [BaseItemKind.LiveTvChannel] })
            .OfType<LiveTvChannel>().ToLookup(item => item.ExternalId ?? string.Empty);

    private static NotSupportedException RecordingNotSupported() => new("NostalgiaTV channels cannot be recorded.");

    private static ChannelConfiguration FindChannel(string channelId) =>
        Plugin.Instance.Configuration.Channels.FirstOrDefault(channel => ChannelKey(channel.Id) == channelId)
        ?? throw new ResourceNotFoundException($"NostalgiaTV channel {channelId} does not exist.");

    private static ProgramInfo ToProgramInfo(string channelId, ScheduledProgram program, BaseItem item)
    {
        var episode = item as Episode;
        return new ProgramInfo
        {
            Id = $"{channelId}_{program.StartUtc:yyyyMMddHHmmss}_{program.ItemId:N}",
            ChannelId = channelId,
            StartDate = program.StartUtc,
            EndDate = program.EndUtc,
            Name = episode?.SeriesName ?? item.Name,
            EpisodeTitle = episode?.Name,
            SeasonNumber = episode?.ParentIndexNumber,
            EpisodeNumber = episode?.IndexNumber,
            SeriesId = episode is null ? null : program.SeriesId.ToString("N"),
            ShowId = program.ItemId.ToString("N"),
            Overview = item.Overview,
            OfficialRating = item.OfficialRatingForComparison,
            CommunityRating = item.CommunityRating,
            ProductionYear = item.ProductionYear,
            OriginalAirDate = item.PremiereDate,
            Genres = [.. episode?.Series?.Genres ?? item.Genres],
            IsSeries = episode is not null,
            IsMovie = program.Kind == ProgramKind.Movie,
            IsRepeat = true,
            ImagePath = LocalImage(item) ?? LocalImage(episode?.Series)
        };
    }

    private static string? LocalImage(BaseItem? item) =>
        item?.GetImageInfo(ImageType.Primary, 0) is { IsLocalFile: true } image ? image.Path : null;
}
