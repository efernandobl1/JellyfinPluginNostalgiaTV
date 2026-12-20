using System.Globalization;
using MediaBrowser.Model.Entities;

namespace Jellyfin.Plugin.NostalgiaTV.Streaming;

internal sealed record OutputSettings(int Height, int VideoBitrateKbps, HardwareAccelerationType Hardware, string? VaapiDevice)
{
    public const string FrameRate = "30000/1001";

    /// <summary>16:9, rounded to an even number as H.264 4:2:0 requires.</summary>
    public int Width => (int)Math.Round(Height * 16 / 18d) * 2;

    public string VideoEncoder => Hardware switch
    {
        HardwareAccelerationType.nvenc => "h264_nvenc",
        HardwareAccelerationType.qsv => "h264_qsv",
        HardwareAccelerationType.amf => "h264_amf",
        HardwareAccelerationType.vaapi => "h264_vaapi",
        HardwareAccelerationType.videotoolbox => "h264_videotoolbox",
        _ => "libx264"
    };

    public bool IsHardware => VideoEncoder != "libx264";
}

/// <summary>Images laid over the program.</summary>
/// <param name="Mask">As big as the picture, on every frame.</param>
/// <param name="Banner">As wide as the picture; slides in at the bottom when the program starts.</param>
internal sealed record Artwork(string? Mask = null, string? Banner = null);

/// <param name="AudioIndex">Position among the file's audio tracks; null when it has none.</param>
internal sealed record FileInput(string Path, TimeSpan Seek, int? AudioIndex);

/// <summary>
/// Every program is encoded to the same format, so that consecutive files form a single valid stream
/// and the client never notices the change.
/// </summary>
internal static class FfmpegCommand
{
    /// <summary>
    /// AAC adds one frame of delay before the sound and fills the last frame (21 ms each). Ending the sound
    /// this much earlier keeps it from overlapping the next program.
    /// </summary>
    private static readonly TimeSpan AudioMargin = TimeSpan.FromMilliseconds(43);

    /// <summary>When the banner enters and leaves, and how long each movement takes.</summary>
    private const string BannerPosition = "H-h*clip(min((t-2)/0.5\\,(16-t)/0.5)\\,0\\,1)";

    /// <param name="input">Null for a test card.</param>
    /// <param name="duration">Exact length of the output.</param>
    /// <param name="timestamp">Timestamp of the first frame within the whole broadcast.</param>
    /// <remarks>Must be at least <see cref="AudioMargin"/> long.</remarks>
    public static List<string> Build(OutputSettings output, FileInput? input, TimeSpan duration, TimeSpan timestamp, Artwork? artwork = null)
    {
        var size = $"{output.Width}:{output.Height}";
        List<string> args = ["-hide_banner", "-loglevel", "error", "-nostdin"];
        if (output.Hardware == HardwareAccelerationType.vaapi)
        {
            args.AddRange(["-vaapi_device", string.IsNullOrEmpty(output.VaapiDevice) ? "/dev/dri/renderD128" : output.VaapiDevice]);
        }

        if (input is null)
        {
            args.AddRange(["-f", "lavfi", "-i", $"smptehdbars=size={output.Width}x{output.Height}:rate={OutputSettings.FrameRate}"]);
        }
        else
        {
            args.AddRange(["-ss", Seconds(input.Seek), "-i", $"file:{input.Path}"]);
        }

        var audioMap = $"0:a:{input?.AudioIndex}";
        if (input?.AudioIndex is null)
        {
            args.AddRange(["-f", "lavfi", "-i", "anullsrc=sample_rate=48000:channel_layout=stereo"]);
            audioMap = "1:a:0";
        }

        // Single images: ffmpeg repeats them for as long as the program lasts.
        var overlays = string.Empty;
        var images = input?.AudioIndex is null ? 2 : 1;
        if (artwork?.Mask is { } mask)
        {
            args.AddRange(["-i", $"file:{mask}"]);
            overlays += $"[picture];[picture][{images++}:v]overlay=0:0";
        }

        // Above the CRT look, whose dark edges would fall on the text.
        if (artwork?.Banner is { } banner)
        {
            args.AddRange(["-i", $"file:{banner}"]);
            overlays += $"[framed];[framed][{images}:v]overlay=0:{BannerPosition}:enable=lt(t\\,16)";
        }

        // Square pixels first (DVD rips), then fit in 16:9. Both streams are extended when the file falls
        // short of its stated length, so the next program always starts on time.
        var video = "[0:V:0]yadif=deint=interlaced,scale=iw*sar:ih,setsar=1,"
            + $"scale={size}:force_original_aspect_ratio=decrease:force_divisible_by=2,pad={size}:(ow-iw)/2:(oh-ih)/2,setsar=1,"
            + $"fps={OutputSettings.FrameRate},tpad=stop=-1:stop_mode=clone{overlays},format={(output.IsHardware ? "nv12" : "yuv420p")}";
        if (output.Hardware == HardwareAccelerationType.vaapi)
        {
            video += ",hwupload";
        }

        args.AddRange(
        [
            "-filter_complex", video + "[video]", "-map", "[video]", "-map", audioMap, "-sn", "-dn", "-map_metadata", "-1", "-map_chapters", "-1",
            "-af", $"aresample=48000:async=1:first_pts=0,aformat=channel_layouts=stereo,apad,atrim=end={Seconds(duration - AudioMargin)}",
            "-t", Seconds(duration),
            "-c:v", output.VideoEncoder
        ]);
        if (!output.IsHardware)
        {
            args.AddRange(["-preset", "veryfast"]);
        }

        // No B-frames and a keyframe every two seconds: clean joins and fast channel changes.
        args.AddRange(
        [
            "-profile:v", "high", "-bf", "0", "-g", "60",
            "-b:v", $"{output.VideoBitrateKbps}k", "-maxrate", $"{output.VideoBitrateKbps}k", "-bufsize", $"{output.VideoBitrateKbps * 2}k",
            "-c:a", "aac", "-b:a", "192k", "-ar", "48000", "-ac", "2",
            "-muxdelay", "0", "-muxpreload", "0", "-output_ts_offset", Seconds(timestamp),
            "-f", "mpegts", "pipe:1"
        ]);
        return args;
    }

    private static string Seconds(TimeSpan value) => value.TotalSeconds.ToString("0.######", CultureInfo.InvariantCulture);
}
