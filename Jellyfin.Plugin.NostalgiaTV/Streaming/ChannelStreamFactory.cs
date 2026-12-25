using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Jellyfin.Plugin.NostalgiaTV.Configuration;
using Jellyfin.Plugin.NostalgiaTV.LiveTv;
using Jellyfin.Plugin.NostalgiaTV.Scheduling;
using MediaBrowser.Common.Configuration;
using MediaBrowser.Controller;
using MediaBrowser.Controller.Configuration;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Entities.TV;
using MediaBrowser.Controller.Library;
using MediaBrowser.Controller.MediaEncoding;
using MediaBrowser.Model.Dto;
using MediaBrowser.Model.Entities;
using MediaBrowser.Model.MediaInfo;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.NostalgiaTV.Streaming;

/// <summary>What is drawn in the picture of a channel. Viewers who need the same one share the encoder.</summary>
internal sealed record PictureLook(CrtLook? Crt, bool Banner, bool Logo = false);

public sealed class ChannelStreamFactory(
    ScheduleService schedules,
    ILibraryManager libraryManager,
    IMediaEncoder mediaEncoder,
    IServerConfigurationManager serverConfiguration,
    IServerApplicationHost applicationHost,
    IHttpContextAccessor httpContext,
    PlayerMenu menu,
    LogoFiles logos,
    ILogger<ChannelStream> logger)
{
    internal string FfmpegPath => mediaEncoder.EncoderPath;

    internal ILogger Logger => logger;

    /// <summary>
    /// The picture for the app that made the current request. The web client draws schedule, logo and CRT by itself,
    /// so that each viewer can adjust them; other apps cannot be extended and get them inside the video.
    /// </summary>
    internal PictureLook LookForCurrentApp()
    {
        var device = httpContext.HttpContext is { } context ? AppDevice(context) : string.Empty;
        return device is null ? new PictureLook(null, false) : menu.LookOf(device).ToPicture();
    }

    /// <summary>Identifies the device that makes a request; null if it uses the web client.</summary>
    internal static string? AppDevice(HttpContext context) => context.User.FindFirst("Jellyfin-Client")?.Value == "Jellyfin Web"
        ? null
        : context.User.FindFirst("Jellyfin-DeviceId")?.Value ?? string.Empty;

    /// <summary>Jellyfin keeps one open stream per source id, so every look needs its own.</summary>
    internal static string SourceId(Guid channelId, PictureLook look) =>
        new Guid(MD5.HashData(Encoding.UTF8.GetBytes($"{channelId:N} {look}"))).ToString("N");

    internal ChannelStream Create(ChannelConfiguration channel, PictureLook look)
    {
        var stream = new ChannelStream(this, channel, look, CreateMediaSource(channel, look), CreateOutputSettings());
        stream.MediaSource.Path = $"{applicationHost.GetApiUrlForLocalAccess()}/LiveTv/LiveStreamFiles/{stream.UniqueId}/stream.ts";
        return stream;
    }

    /// <summary>The format is known beforehand, so Jellyfin does not need to spend seconds probing it.</summary>
    internal MediaSourceInfo CreateMediaSource(ChannelConfiguration channel, PictureLook look)
    {
        var output = CreateOutputSettings();
        return new MediaSourceInfo
        {
            Id = SourceId(channel.Id, look),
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
        schedules.GetProgramAt(Current(channel), utc);

    /// <summary>The channel with the settings saved since it went on air.</summary>
    private static ChannelConfiguration Current(ChannelConfiguration channel) =>
        Plugin.Instance.Configuration.Channels.FirstOrDefault(item => item.Id == channel.Id) ?? channel;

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

    /// <summary>Puts something else in what remains of a program that cannot be played.</summary>
    internal bool Replace(ChannelConfiguration channel, ScheduledProgram program, DateTime utc) =>
        schedules.Replace(Current(channel), program, utc, id => libraryManager.GetItemById(id) is Video video && File.Exists(video.Path));

    internal string? GetMask(CrtLook? look, OutputSettings output)
    {
        if (look is null)
        {
            return null;
        }

        var file = Path.Combine(ArtworkFolder(), string.Create(CultureInfo.InvariantCulture,
            $"crt3-{output.Width}x{output.Height}-{(look.Curvature ? 1 : 0)}{(look.Vignette ? 1 : 0)}-{look.Intensity}-{look.Density}.pgm"));
        if (!File.Exists(file))
        {
            // Written apart first: another channel may be starting with the same mask.
            var draft = $"{file}.{Guid.NewGuid():N}";
            File.WriteAllBytes(draft, CrtMask.Create(look, output.Width, output.Height));
            File.Move(draft, file, true);
        }

        return file;
    }

    /// <summary>Draws the banner for what starts at <paramref name="airTime"/>. Null if it is not possible: the channel matters more.</summary>
    internal string? GetBanner(ChannelConfiguration channel, DateTime airTime, OutputSettings output, string streamId)
    {
        try
        {
            var programs = schedules.GetPrograms(channel, airTime, airTime.AddHours(12)).Take(4).Select(program =>
            {
                var (title, detail, _) = Describe(program);
                return new BannerProgram(program.StartUtc.ToLocalTime(), title, detail);
            }).ToList();
            var file = BannerFile(streamId);
            File.WriteAllBytes(file, ScheduleBanner.Create(channel.Number, channel.Name, programs, output.Width, output.Height));
            return file;
        }
        catch (Exception error)
        {
            logger.LogWarning(error, "Could not draw the schedule of channel {Channel}", channel.Name);
            return null;
        }
    }

    /// <summary>The logo for the corner of the picture. Null if there is none, or it cannot be drawn.</summary>
    internal async Task<string?> GetCornerLogoAsync(ChannelConfiguration channel, OutputSettings output, CancellationToken cancellationToken)
    {
        try
        {
            if (await logos.GetAsync(Current(channel), cancellationToken).ConfigureAwait(false) is not { } logo)
            {
                return null;
            }

            // A file on the server may change without changing its name.
            var version = Convert.ToHexString(MD5.HashData(Encoding.UTF8.GetBytes($"{logo} {File.GetLastWriteTimeUtc(logo):O}")));
            var file = Path.Combine(ArtworkFolder(), $"corner-{version}-{output.Height}.png");
            if (!File.Exists(file))
            {
                if (ChannelArt.CreateCornerLogo(logo, output.Height) is not { } png)
                {
                    return null;
                }

                var draft = $"{file}.{Guid.NewGuid():N}";
                await File.WriteAllBytesAsync(draft, png, cancellationToken).ConfigureAwait(false);
                File.Move(draft, file, true);
            }

            return file;
        }
        catch (Exception error) when (error is not OperationCanceledException)
        {
            logger.LogWarning(error, "Could not draw the logo of channel {Channel}", channel.Name);
            return null;
        }
    }

    /// <summary>Draws the announcement of what starts at <paramref name="startUtc"/>. Null if it is not possible.</summary>
    internal async Task<string?> GetCardAsync(ChannelConfiguration channel, DateTime startUtc, OutputSettings output, string streamId, CancellationToken cancellationToken)
    {
        try
        {
            var current = Current(channel);
            var programs = schedules.GetPrograms(current, startUtc, startUtc.AddHours(12)).Take(3).Select(program =>
            {
                var (title, detail, picture) = Describe(program);
                return new CardProgram(program.StartUtc.ToLocalTime(), title, detail, picture);
            }).ToList();
            if (programs.Count == 0)
            {
                return null;
            }

            var logo = await logos.GetAsync(current, cancellationToken).ConfigureAwait(false);
            var file = CardFile(streamId);
            await File.WriteAllBytesAsync(file, ChannelArt.CreateCard(current.Name, logo, programs, output.Width, output.Height), cancellationToken).ConfigureAwait(false);
            return file;
        }
        catch (Exception error) when (error is not OperationCanceledException)
        {
            logger.LogWarning(error, "Could not announce the next program of channel {Channel}", channel.Name);
            return null;
        }
    }

    private (string Title, string? Detail, string? Picture) Describe(ScheduledProgram program)
    {
        var item = libraryManager.GetItemById(program.ItemId);
        var episode = item as Episode;
        var detail = program.Kind switch
        {
            ProgramKind.Movie => "Película",
            ProgramKind.Special => $"Especial: {item?.Name}",
            _ => episode?.IndexNumber is null ? item?.Name : $"T{episode.ParentIndexNumber}E{episode.IndexNumber} {episode.Name}"
        };
        var owner = episode?.Series ?? item;
        var picture = new[] { (owner, ImageType.Backdrop), (owner, ImageType.Thumb), (item, ImageType.Primary), (owner, ImageType.Primary) }
            .Select(source => source.Item1?.GetImageInfo(source.Item2, 0)).FirstOrDefault(image => image is { IsLocalFile: true } && File.Exists(image.Path))?.Path;
        return (episode?.SeriesName ?? item?.Name ?? string.Empty, detail, picture);
    }

    /// <summary>Also sweeps the ones that could not be deleted in their day.</summary>
    internal void ForgetArtwork(string streamId)
    {
        string[] mine = [BannerFile(streamId), CardFile(streamId)];
        foreach (var file in new[] { "banner-*.png", "card-*.png" }.SelectMany(pattern => Directory.GetFiles(ArtworkFolder(), pattern))
            .Where(file => mine.Contains(file) || File.GetLastWriteTimeUtc(file) < DateTime.UtcNow.AddDays(-2)))
        {
            try
            {
                File.Delete(file);
            }
            catch (IOException)
            {
                // Windows may hold it for a moment after ffmpeg ends.
            }
        }
    }

    private string BannerFile(string streamId) => Path.Combine(ArtworkFolder(), $"banner-{streamId}.png");

    private string CardFile(string streamId) => Path.Combine(ArtworkFolder(), $"card-{streamId}.png");

    private string ArtworkFolder() => Directory.CreateDirectory(Path.Combine(serverConfiguration.ApplicationPaths.CachePath, "nostalgiatv")).FullName;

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
