using Jellyfin.Data;
using Jellyfin.Database.Implementations.Entities;
using Jellyfin.Database.Implementations.Enums;
using Jellyfin.Plugin.NostalgiaTV.LiveTv;
using Jellyfin.Plugin.NostalgiaTV.Scheduling;
using MediaBrowser.Common.Api;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Entities.TV;
using MediaBrowser.Controller.Library;
using MediaBrowser.Controller.Session;
using MediaBrowser.Model.Session;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Jellyfin.Plugin.NostalgiaTV.Api;

public sealed record QueueSummary(int Episodes, double Hours);

public sealed record TemporaryChannel(Guid Id, DateTime ExpiresUtc);

/// <summary>24 hours of a single series: a queue for whoever asks, or a channel for everybody.</summary>
[ApiController]
[Authorize]
[Route("NostalgiaTV/Series/{seriesId:guid}")]
public sealed class SeriesController(
    ChannelCatalog catalog,
    TemporaryChannels channels,
    ILibraryManager libraryManager,
    IUserManager userManager,
    ISessionManager sessions) : ControllerBase
{
    /// <summary>Starts playing in the app that asks.</summary>
    [HttpPost("Queue")]
    public async Task<ActionResult<QueueSummary>> Queue(Guid seriesId, CancellationToken cancellationToken)
    {
        if (CurrentUser() is not { } user || libraryManager.GetItemById<Series>(seriesId, user) is not { } series)
        {
            return NotFound();
        }

        var queue = SeriesQueue.Create(catalog.EpisodesOf(series).Where(episode => libraryManager.GetItemById<BaseItem>(episode.Id, user) is not null), Random.Shared);
        if (queue.Count == 0)
        {
            return NotFound();
        }

        if (!user.HasPermission(PermissionKind.EnableMediaPlayback))
        {
            return Forbid();
        }

        var device = User.FindFirst("Jellyfin-DeviceId")?.Value;
        var session = sessions.Sessions.Where(session => session.DeviceId == device && session.UserId == user.Id).MaxBy(session => session.LastActivityDate);
        if (session is null)
        {
            return Conflict();
        }

        await sessions.SendPlayCommand(
            session.Id,
            session.Id,
            new PlayRequest { ItemIds = [.. queue.Select(episode => episode.Id)], PlayCommand = PlayCommand.PlayNow },
            cancellationToken).ConfigureAwait(false);
        return new QueueSummary(queue.Count, Math.Round(queue.Sum(episode => episode.Duration.TotalHours), 1));
    }

    /// <summary>Everybody with Live TV sees the channel, so it takes the permission to manage it.</summary>
    [HttpPost("Channel")]
    [Authorize(Policy = Policies.LiveTvAccess)]
    public ActionResult<TemporaryChannel> OpenChannel(Guid seriesId)
    {
        if (CurrentUser() is not { } user || libraryManager.GetItemById<Series>(seriesId, user) is not { } series || catalog.EpisodesOf(series).Count == 0)
        {
            return NotFound();
        }

        if (!user.HasPermission(PermissionKind.IsAdministrator) && !user.HasPermission(PermissionKind.EnableLiveTvManagement))
        {
            return Forbid();
        }

        var channel = channels.Open(series);
        return new TemporaryChannel(channel.Id, channel.ExpiresUtc!.Value);
    }

    private User? CurrentUser() =>
        Guid.TryParse(User.FindFirst("Jellyfin-UserId")?.Value, out var id) ? userManager.GetUserById(id) : null;
}
