using System.Security.Cryptography;

namespace Jellyfin.Plugin.NostalgiaTV.Sharing;

/// <summary>A logo is a web address, a file on the server, or an image embedded as a data URI. Only the last one travels well.</summary>
public static class ChannelLogo
{
    public const int MaximumBytes = 2_000_000;

    private const string Prefix = "data:image/";

    public static bool IsWebAddress(string? logo) =>
        Uri.TryCreate(logo, UriKind.Absolute, out var uri) && uri.Scheme is "http" or "https";

    public static bool IsEmbedded(string? logo) => logo?.StartsWith(Prefix, StringComparison.Ordinal) == true;

    /// <summary>The logo as it can be shared: embedded, or a web address. Empty if it is not a usable image.</summary>
    public static string ToPortable(string? logo)
    {
        if (string.IsNullOrEmpty(logo))
        {
            return string.Empty;
        }

        if (IsWebAddress(logo))
        {
            return logo;
        }

        if (IsEmbedded(logo))
        {
            return Decode(logo) is null ? string.Empty : logo;
        }

        try
        {
            var file = new FileInfo(logo);
            return file.Exists && file.Length <= MaximumBytes ? Embed(File.ReadAllBytes(logo)) : string.Empty;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return string.Empty;
        }
    }

    /// <summary>Writes an embedded logo to <paramref name="folder"/>, once, because Jellyfin only takes files and addresses.</summary>
    public static string? ToFile(string logo, string folder)
    {
        if (Decode(logo) is not { } image)
        {
            return null;
        }

        var path = Path.Combine(folder, Convert.ToHexString(SHA256.HashData(image.Bytes))[..32] + "." + image.Extension);
        if (!File.Exists(path))
        {
            Directory.CreateDirectory(folder);
            File.WriteAllBytes(path, image.Bytes);
        }

        return path;
    }

    internal static string Embed(byte[] bytes) =>
        Extension(bytes) is { } extension ? $"{Prefix}{extension};base64,{Convert.ToBase64String(bytes)}" : string.Empty;

    /// <summary>Trusts the content, not the declared type: the file may come from anybody.</summary>
    internal static (byte[] Bytes, string Extension)? Decode(string logo)
    {
        var comma = logo.IndexOf(',', StringComparison.Ordinal);
        if (comma < 0 || !IsEmbedded(logo) || logo.Length > (MaximumBytes * 4 / 3) + 100)
        {
            return null;
        }

        var buffer = new byte[(logo.Length - comma) * 3 / 4];
        return Convert.TryFromBase64Chars(logo.AsSpan(comma + 1), buffer, out var length)
            && buffer[..length] is var bytes && Extension(bytes) is { } extension ? (bytes, extension) : null;
    }

    private static string? Extension(ReadOnlySpan<byte> bytes)
    {
        if (bytes.StartsWith((ReadOnlySpan<byte>)[0x89, 0x50, 0x4E, 0x47]))
        {
            return "png";
        }

        if (bytes.StartsWith((ReadOnlySpan<byte>)[0xFF, 0xD8, 0xFF]))
        {
            return "jpeg";
        }

        if (bytes.StartsWith("GIF8"u8))
        {
            return "gif";
        }

        return bytes.Length > 12 && bytes.StartsWith("RIFF"u8) && bytes[8..].StartsWith("WEBP"u8) ? "webp" : null;
    }
}
