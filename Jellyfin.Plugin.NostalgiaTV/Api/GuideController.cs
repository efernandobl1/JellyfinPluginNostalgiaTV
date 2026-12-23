using Jellyfin.Plugin.NostalgiaTV.LiveTv;
using Jellyfin.Plugin.NostalgiaTV.Scheduling;
using Jellyfin.Plugin.NostalgiaTV.Streaming;
using MediaBrowser.Common.Api;
using MediaBrowser.Controller.Entities.TV;
using MediaBrowser.Controller.Library;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Jellyfin.Plugin.NostalgiaTV.Api;

public sealed record GuideProgram(
    DateTime StartUtc, DateTime EndUtc, string Kind, Guid ItemId, string Title, int? Season, int? Episode, string? EpisodeTitle)
{
    public static GuideProgram From(ScheduledProgram program, ILibraryManager libraryManager)
    {
        var item = libraryManager.GetItemById(program.ItemId);
        var episode = item as Episode;
        return new GuideProgram(
            program.StartUtc,
            program.EndUtc,
            program.Kind.ToString(),
            program.ItemId,
            episode?.SeriesName ?? item?.Name ?? string.Empty,
            episode?.ParentIndexNumber,
            episode?.IndexNumber,
            episode?.Name);
    }
}

/// <param name="CrtInVideo">The app that asks already receives the CRT look inside the video.</param>
/// <param name="ItemId">The channel in Jellyfin's Live TV; null until the guide has been refreshed.</param>
public sealed record GuideChannel(Guid Id, Guid? ItemId, int Number, string Name, string History, string StartDate, string EndDate, bool CrtInVideo, List<GuideProgram> Programs);

/// <summary>What every channel airs, for the schedule shown over the player.</summary>
[ApiController]
[Authorize(Policy = Policies.LiveTvAccess)]
[Route("NostalgiaTV/Guide")]
public sealed class GuideController(ScheduleService schedules, ChannelStreamFactory streams, ILibraryManager libraryManager) : ControllerBase
{
    private static readonly TimeSpan MaximumRange = TimeSpan.FromDays(2);

    [HttpGet]
    public ActionResult<List<GuideChannel>> Get([FromQuery] DateTimeOffset start, [FromQuery] DateTimeOffset end)
    {
        if (end <= start || end - start > MaximumRange)
        {
            return BadRequest("The range must be between 0 and 2 days.");
        }

        var items = NostalgiaLiveTvService.FindItems(libraryManager);
        var crtInVideo = streams.LookForCurrentApp().Crt is not null;
        return Plugin.Instance.Configuration.Channels.Where(channel => channel.Enabled).OrderBy(channel => channel.Number)
            .Select(channel => new GuideChannel(
                channel.Id,
                items[NostalgiaLiveTvService.ChannelKey(channel.Id)].FirstOrDefault()?.Id,
                channel.Number,
                channel.Name,
                channel.History,
                channel.StartDate,
                channel.EndDate,
                crtInVideo,
                [.. schedules.GetPrograms(channel, start.UtcDateTime, end.UtcDateTime).Select(program => GuideProgram.From(program, libraryManager))]))
            .ToList();
    }
}
