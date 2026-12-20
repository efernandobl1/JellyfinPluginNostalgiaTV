using System.Text.Json;
using Jellyfin.Plugin.NostalgiaTV.Configuration;
using MediaBrowser.Common.Configuration;
using MediaBrowser.Model.Dlna;
using MediaBrowser.Model.Entities;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.NostalgiaTV.Streaming;

/// <summary>What one device wants drawn in the video. Keeps the CRT settings while it is off.</summary>
internal sealed record DeviceLook(bool Crt, bool Curvature, bool Vignette, int Intensity, int Density, bool Banner)
{
    public static DeviceLook From(PluginConfiguration settings) => new(
        settings.CrtInApps,
        settings.CrtCurvature,
        settings.CrtVignette,
        Math.Clamp(settings.CrtIntensity, 0, 100),
        Math.Clamp(settings.CrtDensity, 1, 10),
        settings.BannerInApps);

    public PictureLook ToPicture() => new(Crt ? new CrtLook(Curvature, Vignette, Intensity, Density) : null, Banner);
}

/// <param name="Apply">Null goes back to the settings of the plugin.</param>
internal sealed record MenuOption(string Title, Func<DeviceLook, DeviceLook?> Apply);

/// <summary>
/// Settings of the picture inside the player of apps that cannot be extended: they travel as subtitle tracks,
/// the one menu that those apps fill with what the server says. Choosing one makes the app ask for the channel
/// again, and it gets it with the new look.
/// </summary>
public sealed class PlayerMenu(IApplicationPaths paths, ILogger<PlayerMenu> logger)
{
    /// <summary>Far from the real tracks of the channel.</summary>
    private const int FirstIndex = 1000;
    private const int IndexesPerRevision = 20;

    private readonly Lock _lock = new();
    private readonly Dictionary<string, int> _revisions = [];
    private Dictionary<string, DeviceLook>? _looks;

    private string FilePath => Path.Combine(paths.DataPath, "nostalgiatv", "devices.json");

    internal static List<MenuOption> Options(DeviceLook look)
    {
        List<MenuOption> options = [new(look.Crt ? "CRT: apagar" : "CRT: encender", now => now with { Crt = !now.Crt })];
        if (look.Crt)
        {
            if (look.Intensity < 100)
            {
                options.Add(new($"CRT: líneas más oscuras (ahora {look.Intensity} %)", now => now with { Intensity = Math.Min(100, now.Intensity + 10) }));
            }

            if (look.Intensity > 0)
            {
                options.Add(new($"CRT: líneas más suaves (ahora {look.Intensity} %)", now => now with { Intensity = Math.Max(0, now.Intensity - 10) }));
            }

            if (look.Density < 10)
            {
                options.Add(new($"CRT: líneas más separadas (ahora {look.Density})", now => now with { Density = now.Density + 1 }));
            }

            if (look.Density > 1)
            {
                options.Add(new($"CRT: líneas más juntas (ahora {look.Density})", now => now with { Density = now.Density - 1 }));
            }

            options.Add(new(look.Curvature ? "CRT: quitar curvatura" : "CRT: poner curvatura", now => now with { Curvature = !now.Curvature }));
            options.Add(new(look.Vignette ? "CRT: quitar bordes oscuros" : "CRT: poner bordes oscuros", now => now with { Vignette = !now.Vignette }));
        }

        options.Add(new(look.Banner ? "Horarios: quitar franja" : "Horarios: mostrar franja", now => now with { Banner = !now.Banner }));
        options.Add(new("Restablecer imagen y horarios", _ => null));
        return options;
    }

    internal DeviceLook LookOf(string device)
    {
        lock (_lock)
        {
            return Looks().GetValueOrDefault(device) ?? DeviceLook.From(Plugin.Instance.Configuration);
        }
    }

    /// <summary>The options as tracks. Their indexes change with every choice, so that the app accepts the same option twice in a row.</summary>
    internal List<MediaStream> TracksFor(string device)
    {
        lock (_lock)
        {
            var first = FirstIndexOf(device);
            return Options(LookOf(device)).Select((option, position) => ToTrack(option.Title, first + position)).ToList();
        }
    }

    internal static bool IsOption(int? index) => index >= FirstIndex;

    /// <summary>Ignores options of an outdated menu, so that a repeated request does not apply a choice twice.</summary>
    internal void Choose(string device, int index)
    {
        lock (_lock)
        {
            var look = LookOf(device);
            var position = index - FirstIndexOf(device);
            var options = Options(look);
            if (position < 0 || position >= options.Count)
            {
                return;
            }

            _revisions[device] = _revisions.GetValueOrDefault(device) + 1;
            if (options[position].Apply(look) is { } chosen)
            {
                Looks()[device] = chosen;
            }
            else
            {
                Looks().Remove(device);
            }

            Save();
        }
    }

    internal static MediaStream ToTrack(string title, int index)
    {
        // Jellyfin appends language and codec to the title, except when the title already contains them.
        var word = title.Split(' ', ':')[0];
        return new MediaStream
        {
            Type = MediaStreamType.Subtitle,
            Index = index,
            Title = title,
            Codec = word.ToLowerInvariant(),
            LocalizedUndefined = word,

            // "Burned in" is what makes the app ask for the channel again instead of looking for the track in it.
            DeliveryMethod = SubtitleDeliveryMethod.Encode
        };
    }

    private int FirstIndexOf(string device) => FirstIndex + (_revisions.GetValueOrDefault(device) % 100 * IndexesPerRevision);

    private Dictionary<string, DeviceLook> Looks()
    {
        if (_looks is null)
        {
            try
            {
                _looks = File.Exists(FilePath) ? JsonSerializer.Deserialize<Dictionary<string, DeviceLook>>(File.ReadAllText(FilePath)) : null;
            }
            catch (Exception error) when (error is IOException or JsonException or UnauthorizedAccessException)
            {
                logger.LogWarning(error, "Could not read the picture settings of the devices");
            }

            _looks ??= [];
        }

        return _looks;
    }

    private void Save()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
            File.WriteAllText(FilePath, JsonSerializer.Serialize(Looks()));
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            logger.LogWarning(error, "Could not save the picture settings of the devices");
        }
    }
}
