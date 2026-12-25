using System.Globalization;
using SkiaSharp;

namespace Jellyfin.Plugin.NostalgiaTV.Streaming;

internal sealed record BannerProgram(DateTime StartLocal, string Title, string? Detail);

/// <summary>
/// The strip that tells what is on and what comes next, for apps where the plugin cannot draw its own panel.
/// SkiaSharp comes with the server; if it cannot load there, creating a banner throws.
/// </summary>
internal static class ScheduleBanner
{
    private static readonly Lazy<SKTypeface> Typeface = new(() =>
    {
        using var font = typeof(ScheduleBanner).Assembly.GetManifestResourceStream("Jellyfin.Plugin.NostalgiaTV.Streaming.Fonts.vt323.ttf")!;
        return SKTypeface.FromStream(font);
    });

    public static SKTypeface Font => Typeface.Value;

    /// <param name="programs">The one on air first.</param>
    /// <returns>A PNG as wide as the picture.</returns>
    public static byte[] Create(int channelNumber, string channelName, IReadOnlyList<BannerProgram> programs, int width, int height)
    {
        // Two columns: what is on at the left and what follows at the right, to hide as little of the picture as possible.
        var line = height / 20f;
        var margin = width / 18f; // Televisions may hide the very edge of the picture.
        var bannerHeight = (int)(line * 4.6f);
        using var surface = SKSurface.Create(new SKImageInfo(width, bannerHeight, SKColorType.Rgba8888, SKAlphaType.Premul))
            ?? throw new InvalidOperationException("Could not create the image.");
        var canvas = surface.Canvas;
        canvas.Clear(SKColors.Transparent);
        using (var background = new SKPaint { Color = new SKColor(12, 14, 34, 225) })
        {
            canvas.DrawRect(0, 0, width, bannerHeight, background);
        }

        using var amber = new SKPaint { Color = new SKColor(255, 181, 71), IsAntialias = true };
        using var white = new SKPaint { Color = new SKColor(236, 232, 220), IsAntialias = true };
        using var soft = new SKPaint { Color = new SKColor(178, 176, 190), IsAntialias = true };
        canvas.DrawRect(0, 0, width, Math.Max(2, height / 180f), amber);
        using var font = new SKFont(Typeface.Value, line);
        using var large = new SKFont(Typeface.Value, line * 1.4f);
        var next = programs.Skip(1).Take(3).ToList();
        var right = next.Count == 0 ? width - margin : width * 0.54f;
        var leftWidth = right - margin - (next.Count == 0 ? 0 : line);

        canvas.DrawText(Fit($"{channelNumber.ToString(CultureInfo.InvariantCulture)}  {channelName}", font, leftWidth), margin, line * 1.2f, font, amber);
        if (programs.Count > 0)
        {
            canvas.DrawText(Fit(programs[0].Title, large, leftWidth), margin, line * 2.55f, large, white);
            canvas.DrawText(Fit(programs[0].Detail ?? string.Empty, font, leftWidth), margin, line * 3.65f, font, soft);
        }

        var timeWidth = font.MeasureText("00:00 ") + (line / 5);
        for (var index = 0; index < next.Count; index++)
        {
            var y = line * (1.2f + (index * 1.225f));
            canvas.DrawText(next[index].StartLocal.ToString("HH:mm", CultureInfo.InvariantCulture), right, y, font, amber);
            canvas.DrawText(Fit(next[index].Title, font, width - margin - right - timeWidth), right + timeWidth, y, font, white);
        }

        using var image = surface.Snapshot();
        using var png = image.Encode(SKEncodedImageFormat.Png, 100);
        return png.ToArray();
    }

    /// <summary>Shortens a text that does not fit.</summary>
    public static string Fit(string text, SKFont font, float width)
    {
        if (font.MeasureText(text) <= width)
        {
            return text;
        }

        var length = text.Length;
        while (length > 0 && font.MeasureText(text[..length] + "…") > width)
        {
            length--;
        }

        return text[..length].TrimEnd() + "…";
    }
}
