using System.Globalization;
using System.Numerics;
using System.Text;

namespace Jellyfin.Plugin.NostalgiaTV.Streaming;

/// <param name="Intensity">Darkness of the lines, 0 to 100.</param>
/// <param name="Density">Separation of the lines, 1 to <see cref="MaxDensity"/>.</param>
internal sealed record CrtLook(bool Curvature, bool Vignette, int Intensity, int Density)
{
    /// <summary>Farther apart they no longer look like the lines of a tube.</summary>
    public const int MaxDensity = 5;
}

/// <summary>
/// The look of a tube television as a black image of varying opacity, which ffmpeg lays over every frame.
/// Same shapes as the CSS in guide.js, so that a channel looks alike in the web client and everywhere else.
/// </summary>
internal static class CrtMask
{
    /// <summary>Height for which the line sizes are meant.</summary>
    private const double ReferenceHeight = 720;
    private const int TelevisionHeight = 1080;

    /// <summary>A PAM file: raw pixels after a short header, which ffmpeg reads without any library.</summary>
    public static byte[] Create(CrtLook look, int width, int height)
    {
        var header = Encoding.ASCII.GetBytes(string.Create(CultureInfo.InvariantCulture,
            $"P7\nWIDTH {width}\nHEIGHT {height}\nDEPTH 4\nMAXVAL 255\nTUPLTYPE RGB_ALPHA\nENDHDR\n"));
        var file = new byte[header.Length + (width * height * 4)];
        header.CopyTo(file, 0);
        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
            {
                file[header.Length + (((y * width) + x) * 4) + 3] = (byte)Math.Round(Darkness(look, x, y, width, height) * 255);
            }
        }

        return file;
    }

    internal static double Darkness(CrtLook look, int x, int y, int width, int height)
    {
        var scale = height / ReferenceHeight;
        var period = Period(look.Density, height);
        var thickness = Math.Clamp((int)Math.Round(scale), 1, period / 2);
        var light = y % period < thickness ? 1 - (look.Intensity / 100d) : 1;

        // 0 in the center, 1 in the corners.
        var fromCenter = Math.Sqrt((Square((2d * (x + 0.5) / width) - 1) + Square((2d * (y + 0.5) / height) - 1)) / 2);
        light *= 1 - (look switch
        {
            { Curvature: true, Vignette: true } => Ramp(fromCenter, 0.4) * 0.8,
            { Vignette: true } => Ramp(fromCenter, 0.5) * 0.7,
            { Curvature: true } => Ramp(fromCenter, 0.6) * 0.5,
            _ => 0
        });

        if (look.Curvature)
        {
            var toEdge = Math.Min(Math.Min(x, width - 1 - x), Math.Min(y, height - 1 - y)) / scale;
            light *= (1 - (0.3 * Square(1 - Math.Min(1, toEdge / 40)))) * (1 - (0.2 * Square(1 - Math.Min(1, toEdge / 15))));
        }

        return 1 - light;
    }

    /// <summary>
    /// Rows from one line to the next. A whole number of rows also on a 1080p or 4K television, which enlarges the
    /// picture: otherwise some lines would be closer than others.
    /// </summary>
    internal static int Period(int density, int height)
    {
        var step = height / (int)BigInteger.GreatestCommonDivisor(height, TelevisionHeight);
        // The closest possible is one dark row and one lit.
        var closest = Math.Max(2, step);
        return density <= 1 ? closest : Math.Max(closest, (int)Math.Round(density * 2 * height / ReferenceHeight / step) * step);
    }

    private static double Ramp(double value, double start) => Math.Clamp((value - start) / (1 - start), 0, 1);

    private static double Square(double value) => value * value;
}
