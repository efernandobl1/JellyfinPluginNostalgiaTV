using System.Globalization;
using Jellyfin.Plugin.NostalgiaTV.Configuration;
using Jellyfin.Plugin.NostalgiaTV.Scheduling;
using MediaBrowser.Controller.Entities.TV;
using MediaBrowser.Controller.Library;
using MediaBrowser.Controller.Session;
using MediaBrowser.Model.Entities;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.NostalgiaTV.LiveTv;

/// <summary>Channels of a single series that anybody may start and that disappear after a day.</summary>
public sealed class TemporaryChannels(ISessionManager sessions, ILibraryManager libraryManager, ILogger<TemporaryChannels> logger) : BackgroundService
{
    private static readonly TimeSpan Life = TimeSpan.FromDays(1);

    private readonly Lock _lock = new();

    /// <summary>The channel of a series for the next 24 hours: the one it already has, or a new one.</summary>
    public ChannelConfiguration Open(Series series)
    {
        lock (_lock)
        {
            var settings = Plugin.Instance.Configuration;
            var expires = DateTime.UtcNow + Life;
            var channel = settings.Channels.Find(other => other.ExpiresUtc is not null && other.Series.Exists(source => source.ItemId == series.Id));
            if (channel is null)
            {
                channel = Create(series, settings.Channels);

                // A new list, because others may be reading the old one.
                settings.Channels = [.. settings.Channels, channel];
            }

            channel.ExpiresUtc = expires;
            channel.History = $"Canal temporal: 24 horas solo de {series.Name}. Termina el "
                + expires.ToLocalTime().ToString("d 'de' MMMM 'a las' HH:mm", CultureInfo.GetCultureInfo("es")) + ".";
            Plugin.Instance.UpdateConfiguration(settings);
            return channel;
        }
    }

    internal static ChannelConfiguration Create(Series series, List<ChannelConfiguration> others)
    {
        var source = ChannelCatalog.OnlyEpisodesOf(series);
        LibraryMatcher.Identify(source, series);
        return new ChannelConfiguration
        {
            Id = Guid.NewGuid(),
            Name = series.Name,
            Number = others.Select(channel => channel.Number).DefaultIfEmpty(0).Max() + 1,
            Logo = new[] { ImageType.Logo, ImageType.Primary }.Select(type => series.GetImageInfo(type, 0)).FirstOrDefault(image => image is { IsLocalFile: true })?.Path ?? string.Empty,

            // In the language in which the other channels already air it, or air anything.
            AudioPreference = others.OrderByDescending(channel => channel.Series.Exists(other => other.ItemId == series.Id))
                .Select(channel => channel.AudioPreference).FirstOrDefault(preference => preference.Length > 0) ?? string.Empty,
            Series = [source]
        };
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromMinutes(1));
        while (await timer.WaitForNextTickAsync(stoppingToken).ConfigureAwait(false))
        {
            try
            {
                CloseExpired();
            }
            catch (Exception error)
            {
                logger.LogError(error, "Could not remove the expired channels");
            }
        }
    }

    /// <summary>Those still being watched stay until the last viewer leaves.</summary>
    private void CloseExpired()
    {
        lock (_lock)
        {
            var settings = Plugin.Instance.Configuration;
            var expired = settings.Channels.Where(channel => channel.ExpiresUtc < DateTime.UtcNow).ToList();
            if (expired.Count == 0)
            {
                return;
            }

            var watched = sessions.Sessions.Select(session => session.NowPlayingItem?.Id).ToHashSet();
            var items = NostalgiaLiveTvService.FindItems(libraryManager);
            expired.RemoveAll(channel => items[NostalgiaLiveTvService.ChannelKey(channel.Id)].Any(item => watched.Contains(item.Id)));
            if (expired.Count > 0)
            {
                settings.Channels = [.. settings.Channels.Except(expired)];
                Plugin.Instance.UpdateConfiguration(settings);
            }
        }
    }
}
