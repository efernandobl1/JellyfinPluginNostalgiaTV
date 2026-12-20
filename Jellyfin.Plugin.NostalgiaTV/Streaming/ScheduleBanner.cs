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

    /// <param name="programs">The one on air first.</param>
    /// <returns>A PNG as wide as the picture.</returns>
    public static byte[] Create(int channelNumber, string channelName, IReadOnlyList<BannerProgram> programs, int width, int height)
    {
        var line = height / 15f;
        var margin = width / 18f; // Televisions may hide the very edge of the picture.
        var bannerHeight = (int)(line * (programs.Count + 2.4f));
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
        canvas.DrawRect(0, 0, width, Math.Max(2, height / 180f), amber);
        using var font = new SKFont(Typeface.Value, line);
        var y = line * 1.15f;
        canvas.DrawText(Fit($"{channelNumber.ToString(CultureInfo.InvariantCulture)}  {channelName}", font, width - (2 * margin)), margin, y, font, amber);

        var timeWidth = font.MeasureText("00:00 ") + (line / 4);
        for (var index = 0; index < programs.Count; index++)
        {
            y += line;
            var program = programs[index];
            canvas.DrawText(index == 0 ? "AHORA" : program.StartLocal.ToString("HH:mm", CultureInfo.InvariantCulture), margin, y, font, amber);
            var text = string.IsNullOrEmpty(program.Detail) ? program.Title : $"{program.Title} · {program.Detail}";
            canvas.DrawText(Fit(text, font, width - (2 * margin) - timeWidth), margin + timeWidth, y, font, white);
        }

        using var image = surface.Snapshot();
        using var png = image.Encode(SKEncodedImageFormat.Png, 100);
        return png.ToArray();
    }

    private static string Fit(string text, SKFont font, float width)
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
