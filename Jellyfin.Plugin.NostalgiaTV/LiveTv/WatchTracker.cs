using Jellyfin.Plugin.NostalgiaTV.Configuration;
using Jellyfin.Plugin.NostalgiaTV.Scheduling;
using MediaBrowser.Controller.Library;
using MediaBrowser.Controller.LiveTv;
using MediaBrowser.Controller.Session;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.NostalgiaTV.LiveTv;

/// <summary>Marks as played in the library what somebody watches on a channel, with any app.</summary>
public sealed class WatchTracker : IHostedService
{
    private readonly ISessionManager _sessions;
    private readonly ILibraryManager _libraryManager;
    private readonly ILogger<WatchTracker> _logger;
    private readonly WatchLedger _ledger;

    public WatchTracker(ISessionManager sessions, ScheduleService schedules, ILibraryManager libraryManager, ILogger<WatchTracker> logger)
    {
        _sessions = sessions;
        _libraryManager = libraryManager;
        _logger = logger;
        _ledger = new WatchLedger(
            (channelId, utc) => Find(channel => channel.Id == channelId) is { } channel ? schedules.GetProgramAt(channel, utc) : null,
            itemId => libraryManager.GetItemById(itemId)?.RunTimeTicks is { } ticks ? TimeSpan.FromTicks(ticks) : null);
    }

    public Task StartAsync(CancellationToken cancellationToken)
    {
        _sessions.PlaybackStart += OnProgress;
        _sessions.PlaybackProgress += OnProgress;
        _sessions.PlaybackStopped += OnStopped;
        return Task.CompletedTask;
    }

    public Task StopAsync(CancellationToken cancellationToken)
    {
        _sessions.PlaybackStart -= OnProgress;
        _sessions.PlaybackProgress -= OnProgress;
        _sessions.PlaybackStopped -= OnStopped;
        return Task.CompletedTask;
    }

    private void OnProgress(object? sender, PlaybackProgressEventArgs progress) => Follow(progress, ended: false);

    private void OnStopped(object? sender, PlaybackStopEventArgs stop) => Follow(stop, ended: true);

    private void Follow(PlaybackProgressEventArgs progress, bool ended)
    {
        // The automated ones are guesses of the server between two reports of the app.
        if (progress.IsAutomated || progress.Session is not { } session)
        {
            return;
        }

        try
        {
            if (!Plugin.Instance.Configuration.MarkWatched
                || progress.Item is not LiveTvChannel item
                || Find(channel => NostalgiaLiveTvService.ChannelKey(channel.Id) == item.ExternalId) is not { } channel)
            {
                _ledger.Forget(session.Id);
                return;
            }

            var report = new WatchReport(session.Id, progress.PlaySessionId, channel.Id, [.. progress.Users.Select(user => user.Id)], progress.IsPaused, ended, DateTime.UtcNow);
            foreach (var (userId, itemId) in _ledger.Add(report))
            {
                if (_libraryManager.GetItemById(itemId) is { } watched)
                {
                    watched.MarkPlayed(progress.Users.First(user => user.Id == userId), DateTime.UtcNow, resetPosition: true);
                    _logger.LogInformation("Item {Item} counts as played after airing on channel {Channel}", itemId, channel.Name);
                }
            }
        }
        catch (Exception error)
        {
            // It runs inside the report of the app, which must not fail because of this.
            _logger.LogError(error, "Could not follow what is watched on a channel");
        }
    }

    private static ChannelConfiguration? Find(Predicate<ChannelConfiguration> match) => Plugin.Instance.Configuration.Channels.Find(match);
}
