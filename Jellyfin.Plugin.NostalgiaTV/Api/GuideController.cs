using Jellyfin.Plugin.NostalgiaTV.LiveTv;
using Jellyfin.Plugin.NostalgiaTV.Scheduling;
using Jellyfin.Plugin.NostalgiaTV.Streaming;
using MediaBrowser.Common.Api;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Entities.TV;
using MediaBrowser.Controller.Library;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Jellyfin.Plugin.NostalgiaTV.Api;

/// <param name="CardSeconds">The end of the slot that announces the next program.</param>
/// <param name="Ratio">Shape of the picture, which may be narrower than that of the channel.</param>
public sealed record GuideProgram(
    DateTime StartUtc, DateTime EndUtc, string Kind, Guid ItemId, string Title, int? Season, int? Episode, string? EpisodeTitle,
    int CardSeconds, double? Ratio)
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
            episode?.Name,
            (int)program.Card.TotalSeconds,
            RatioOf(item));
    }

    /// <summary>The pixels of a DVD are not square: its size does not tell whether it is 4:3, which is what old series are.</summary>
    private static double? RatioOf(BaseItem? item) => item switch
    {
        { Width: 704 or 720, Height: 480 or 576 } => 4d / 3,
        { Width: > 0, Height: > 0 } => (double)item.Width / item.Height,
        _ => null
    };
}

/// <param name="CrtInVideo">The app that asks already receives the CRT look inside the video.</param>
/// <param name="LogoInVideo">The same, about the logo in the corner.</param>
/// <param name="ItemId">The channel in Jellyfin's Live TV; null until the guide has been refreshed.</param>
public sealed record GuideChannel(Guid Id, Guid? ItemId, int Number, string Name, string History, string StartDate, string EndDate, bool CrtInVideo, bool LogoInVideo, List<GuideProgram> Programs);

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
        var look = streams.LookForCurrentApp();
        return Plugin.Instance.Configuration.Channels.Where(channel => channel.Enabled).OrderBy(channel => channel.Number)
            .Select(channel => new GuideChannel(
                channel.Id,
                items[NostalgiaLiveTvService.ChannelKey(channel.Id)].FirstOrDefault()?.Id,
                channel.Number,
                channel.Name,
                channel.History,
                channel.StartDate,
                channel.EndDate,
                look.Crt is not null,
                look.Logo,
                [.. schedules.GetPrograms(channel, start.UtcDateTime, end.UtcDateTime).Select(program => GuideProgram.From(program, libraryManager))]))
            .ToList();
    }
}
