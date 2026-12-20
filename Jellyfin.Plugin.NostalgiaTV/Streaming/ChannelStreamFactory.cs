using Jellyfin.Plugin.NostalgiaTV.Configuration;
using Jellyfin.Plugin.NostalgiaTV.LiveTv;
using Jellyfin.Plugin.NostalgiaTV.Scheduling;
using MediaBrowser.Common.Configuration;
using MediaBrowser.Controller;
using MediaBrowser.Controller.Configuration;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Library;
using MediaBrowser.Controller.MediaEncoding;
using MediaBrowser.Model.Dto;
using MediaBrowser.Model.Entities;
using MediaBrowser.Model.MediaInfo;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.NostalgiaTV.Streaming;

public sealed class ChannelStreamFactory(
    ScheduleService schedules,
    ILibraryManager libraryManager,
    IMediaEncoder mediaEncoder,
    IServerConfigurationManager serverConfiguration,
    IServerApplicationHost applicationHost,
    ILogger<ChannelStream> logger)
{
    internal string FfmpegPath => mediaEncoder.EncoderPath;

    internal ILogger Logger => logger;

    internal ChannelStream Create(ChannelConfiguration channel)
    {
        var stream = new ChannelStream(this, channel, CreateMediaSource(channel), CreateOutputSettings());
        stream.MediaSource.Path = $"{applicationHost.GetApiUrlForLocalAccess()}/LiveTv/LiveStreamFiles/{stream.UniqueId}/stream.ts";
        return stream;
    }

    /// <summary>The format is known beforehand, so Jellyfin does not need to spend seconds probing it.</summary>
    internal MediaSourceInfo CreateMediaSource(ChannelConfiguration channel)
    {
        var output = CreateOutputSettings();
        return new MediaSourceInfo
        {
            Id = NostalgiaLiveTvService.ChannelKey(channel.Id),
            Name = channel.Name,
            Protocol = MediaProtocol.Http,
            Container = "ts",
            IsInfiniteStream = true,
            RequiresOpening = true,
            RequiresClosing = true,
            SupportsProbing = false,

            // Otherwise Jellyfin's ffmpeg analyzes 200 seconds of the stream before showing anything.
            AnalyzeDurationMs = 1000,

            // The stream URL points to the server itself; clients must go through a remux.
            SupportsDirectPlay = false,
            SupportsDirectStream = true,
            SupportsTranscoding = true,
            MediaStreams =
            [
                new MediaStream
                {
                    Type = MediaStreamType.Video,
                    Index = 0,
                    Codec = "h264",
                    Profile = "High",
                    Level = output.Height > 720 ? 40 : 31,
                    Width = output.Width,
                    Height = output.Height,
                    AspectRatio = "16:9",
                    PixelFormat = "yuv420p",
                    BitDepth = 8,
                    RefFrames = 1,
                    AverageFrameRate = 30000f / 1001,
                    RealFrameRate = 30000f / 1001,
                    BitRate = output.VideoBitrateKbps * 1000,
                    IsAVC = false
                },
                new MediaStream
                {
                    Type = MediaStreamType.Audio,
                    Index = 1,
                    Codec = "aac",
                    Profile = "LC",
                    Channels = 2,
                    ChannelLayout = "stereo",
                    SampleRate = 48000,
                    BitRate = 192000,
                    IsDefault = true
                }
            ]
        };
    }

    internal ScheduledProgram? GetProgramAt(ChannelConfiguration channel, DateTime utc) =>
        schedules.GetProgramAt(Plugin.Instance.Configuration.Channels.FirstOrDefault(item => item.Id == channel.Id) ?? channel, utc);

    internal FileInput? GetInput(ChannelConfiguration channel, ScheduledProgram program, TimeSpan seek)
    {
        if (libraryManager.GetItemById(program.ItemId) is not Video video || !File.Exists(video.Path))
        {
            return null;
        }

        var audio = video.GetMediaStreams().Where(stream => stream.Type == MediaStreamType.Audio && !stream.IsExternal)
            .OrderBy(stream => stream.Index).ToList();
        return new FileInput(video.Path, seek, AudioTrackPicker.Pick(audio, channel.AudioPreference));
    }

    private OutputSettings CreateOutputSettings()
    {
        var settings = Plugin.Instance.Configuration;
        var encoding = serverConfiguration.GetEncodingOptions();
        return new OutputSettings(
            Math.Clamp(settings.VideoHeight, 240, 1080) / 2 * 2,
            Math.Clamp(settings.VideoBitrateKbps, 500, 20000),
            settings.UseHardwareEncoding ? encoding.HardwareAccelerationType : HardwareAccelerationType.none,
            encoding.VaapiDevice);
    }
}

internal static class AudioTrackPicker
{
    /// <summary>First track whose language equals, or whose title contains, the earliest matching preference.</summary>
    public static int? Pick(List<MediaStream> tracks, string preference)
    {
        if (tracks.Count == 0)
        {
            return null;
        }

        foreach (var wanted in preference.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var match = tracks.FindIndex(track => string.Equals(track.Language, wanted, StringComparison.OrdinalIgnoreCase)
                || track.Title?.Contains(wanted, StringComparison.OrdinalIgnoreCase) == true);
            if (match >= 0)
            {
                return match;
            }
        }

        return Math.Max(0, tracks.FindIndex(track => track.IsDefault));
    }
}
