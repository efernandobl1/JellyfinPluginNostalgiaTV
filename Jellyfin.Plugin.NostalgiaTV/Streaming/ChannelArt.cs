using System.Globalization;
using SkiaSharp;

namespace Jellyfin.Plugin.NostalgiaTV.Streaming;

/// <param name="Picture">Image file of the program; null if there is none.</param>
internal sealed record CardProgram(DateTime StartLocal, string Title, string? Detail, string? Picture = null);

/// <summary>What each channel draws with its own logo and color.</summary>
internal static class ChannelArt
{
    private const int Hues = 24;

    private static readonly SKColor White = new(245, 242, 232);

    /// <summary>The logo as it stays in a corner of the picture: small and translucent.</summary>
    /// <returns>A PNG, or null if the file is not an image that can be drawn.</returns>
    public static byte[]? CreateCornerLogo(string logoFile, int height)
    {
        using var logo = SKBitmap.Decode(logoFile);
        if (logo is null)
        {
            return null;
        }

        var size = Fit(logo, height * 0.2f, height * 0.1f);
        using var surface = CreateSurface((int)Math.Ceiling(size.Width), (int)Math.Ceiling(size.Height));
        using var paint = new SKPaint { Color = SKColors.White.WithAlpha(140), IsAntialias = true };
        Draw(surface.Canvas, logo, new SKRect(0, 0, size.Width, size.Height), paint);
        return ToPng(surface);
    }

    /// <summary>The picture that announces what comes next, between two programs.</summary>
    /// <param name="programs">The one that is about to start first, and those after it.</param>
    public static byte[] CreateCard(string channelName, string? logoFile, IReadOnlyList<CardProgram> programs, int width, int height)
    {
        using var logo = logoFile is null ? null : SKBitmap.Decode(logoFile);
        using var picture = programs[0].Picture is { } file ? SKBitmap.Decode(file) : null;
        var color = Darken(ColorOf(logo));
        using var surface = CreateSurface(width, height);
        var canvas = surface.Canvas;
        canvas.Clear(color);

        if (picture is not null)
        {
            // A landscape fills the picture; a poster stands at the right.
            var isPoster = picture.Width < picture.Height;
            var area = isPoster ? new SKRect(width * 0.66f, height * 0.12f, width * 0.94f, height * 0.72f) : new SKRect(width * 0.3f, 0, width, height);
            var scale = isPoster ? Math.Min(area.Width / picture.Width, area.Height / picture.Height) : Math.Max(area.Width / picture.Width, area.Height / picture.Height);
            var (w, h) = (picture.Width * scale, picture.Height * scale);
            canvas.Save();
            canvas.ClipRect(area);
            using var opaque = new SKPaint { Color = SKColors.White, IsAntialias = true };
            Draw(canvas, picture, SKRect.Create(area.MidX - (w / 2), area.MidY - (h / 2), w, h), opaque);
            canvas.Restore();
            if (!isPoster)
            {
                using var shade = new SKPaint();
                shade.Shader = SKShader.CreateLinearGradient(new SKPoint(area.Left, 0), new SKPoint(width, 0), [color, color.WithAlpha(210), color.WithAlpha(40)], [0, 0.3f, 1], SKShaderTileMode.Clamp);
                canvas.DrawRect(area.Left - 1, 0, area.Width + 1, height, shade);
            }
        }

        var margin = width / 14f; // Televisions may hide the very edge of the picture.
        var line = height / 16f;
        using var amber = new SKPaint { Color = new SKColor(255, 196, 92), IsAntialias = true };
        using var white = new SKPaint { Color = White, IsAntialias = true };
        using var soft = new SKPaint { Color = White.WithAlpha(205), IsAntialias = true };
        using var small = new SKFont(ScheduleBanner.Font, line);
        using var large = new SKFont(ScheduleBanner.Font, line * 2.2f);

        if (logo is not null)
        {
            var size = Fit(logo, width * 0.26f, height * 0.2f);
            using var paint = new SKPaint { Color = SKColors.White, IsAntialias = true };
            Draw(canvas, logo, SKRect.Create(margin, height * 0.1f, size.Width, size.Height), paint);
        }
        else
        {
            canvas.DrawText(ScheduleBanner.Fit(channelName, large, width * 0.5f), margin, height * 0.22f, large, white);
        }

        var room = width * 0.56f;
        canvas.DrawText("A continuación…", margin, height * 0.46f, small, amber);
        var y = height * 0.46f;
        foreach (var part in Wrap(programs[0].Title, large, room))
        {
            y += line * 2;
            canvas.DrawText(part, margin, y, large, white);
        }

        if (programs[0].Detail is { Length: > 0 } detail)
        {
            canvas.DrawText(ScheduleBanner.Fit(detail, small, room), margin, y + (line * 1.3f), small, soft);
        }

        // What follows it, along a strip at the bottom.
        var later = programs.Skip(1).Take(2).ToList();
        if (later.Count > 0)
        {
            var top = height - (line * 2.4f);
            using var strip = new SKPaint { Color = new SKColor(0, 0, 0, 130) };
            canvas.DrawRect(0, top, width, line * 2.4f, strip);
            var column = (width - (margin * 2)) / later.Count;
            for (var index = 0; index < later.Count; index++)
            {
                var time = later[index].StartLocal.ToString("HH:mm", CultureInfo.InvariantCulture) + "  ";
                var x = margin + (column * index);
                canvas.DrawText(time, x, top + (line * 1.4f), small, amber);
                var start = small.MeasureText(time);
                canvas.DrawText(ScheduleBanner.Fit(later[index].Title, small, column - start - line), x + start, top + (line * 1.4f), small, white);
            }
        }

        return ToPng(surface);
    }

    /// <summary>The most vivid color of a logo; night blue if it has none.</summary>
    internal static SKColor ColorOf(SKBitmap? logo)
    {
        var weights = new float[Hues];
        var sums = new (float Red, float Green, float Blue)[Hues];
        if (logo is not null)
        {
            for (var y = 0; y < logo.Height; y += Math.Max(1, logo.Height / 48))
            {
                for (var x = 0; x < logo.Width; x += Math.Max(1, logo.Width / 48))
                {
                    var pixel = logo.GetPixel(x, y);
                    pixel.ToHsv(out var hue, out var saturation, out var value);
                    if (pixel.Alpha < 128 || saturation < 35 || value < 25)
                    {
                        continue;
                    }

                    var bin = (int)(hue / 360 * Hues) % Hues;
                    var weight = saturation * value;
                    weights[bin] += weight;
                    sums[bin] = (sums[bin].Red + (pixel.Red * weight), sums[bin].Green + (pixel.Green * weight), sums[bin].Blue + (pixel.Blue * weight));
                }
            }
        }

        var best = Array.IndexOf(weights, weights.Max());
        return weights[best] > 0
            ? new SKColor((byte)MathF.Round(sums[best].Red / weights[best]), (byte)MathF.Round(sums[best].Green / weights[best]), (byte)MathF.Round(sums[best].Blue / weights[best]))
            : new SKColor(24, 30, 82);
    }

    /// <summary>White text must be readable on it, also if the logo is yellow.</summary>
    internal static SKColor Darken(SKColor color)
    {
        var luminance = ((0.2126 * color.Red) + (0.7152 * color.Green) + (0.0722 * color.Blue)) / 255;
        var factor = Math.Min(1, 0.2 / Math.Max(luminance, 0.01));
        return new SKColor((byte)(color.Red * factor), (byte)(color.Green * factor), (byte)(color.Blue * factor));
    }

    /// <summary>In two lines at most.</summary>
    private static IEnumerable<string> Wrap(string text, SKFont font, float width)
    {
        if (font.MeasureText(text) <= width)
        {
            return [text];
        }

        var space = -1;
        for (var next = text.IndexOf(' ', StringComparison.Ordinal); next >= 0 && font.MeasureText(text[..next]) <= width; next = text.IndexOf(' ', next + 1))
        {
            space = next;
        }

        return space < 0 ? [ScheduleBanner.Fit(text, font, width)] : [text[..space], ScheduleBanner.Fit(text[(space + 1)..], font, width)];
    }

    private static SKSize Fit(SKBitmap image, float width, float height)
    {
        var scale = Math.Min(width / image.Width, height / image.Height);
        return new SKSize(Math.Max(1, image.Width * scale), Math.Max(1, image.Height * scale));
    }

    private static void Draw(SKCanvas canvas, SKBitmap bitmap, SKRect place, SKPaint paint)
    {
        // With mipmaps, a big logo is still clean when it is drawn small.
        using var image = SKImage.FromBitmap(bitmap);
        canvas.DrawImage(image, place, new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear), paint);
    }

    private static SKSurface CreateSurface(int width, int height)
    {
        var surface = SKSurface.Create(new SKImageInfo(width, height, SKColorType.Rgba8888, SKAlphaType.Premul))
            ?? throw new InvalidOperationException("Could not create the image.");
        surface.Canvas.Clear(SKColors.Transparent);
        return surface;
    }

    private static byte[] ToPng(SKSurface surface)
    {
        using var image = surface.Snapshot();
        using var png = image.Encode(SKEncodedImageFormat.Png, 100);
        return png.ToArray();
    }
}
