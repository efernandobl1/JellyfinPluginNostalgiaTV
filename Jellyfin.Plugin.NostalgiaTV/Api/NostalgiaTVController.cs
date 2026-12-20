using Jellyfin.Plugin.NostalgiaTV.Configuration;
using Jellyfin.Plugin.NostalgiaTV.LiveTv;
using Jellyfin.Plugin.NostalgiaTV.Scheduling;
using MediaBrowser.Common.Api;
using MediaBrowser.Controller.Library;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Jellyfin.Plugin.NostalgiaTV.Api;

/// <summary>Endpoints used by the settings page.</summary>
[ApiController]
[Authorize(Policy = Policies.RequiresElevation)]
[Route("NostalgiaTV/Channels/{channelId:guid}")]
public sealed class NostalgiaTVController(ScheduleService schedules, GuideRefresher guide, ILibraryManager libraryManager) : ControllerBase
{
    /// <summary>What the channel airs during the next 24 hours.</summary>
    [HttpGet("Upcoming")]
    public ActionResult<IEnumerable<GuideProgram>> GetUpcoming(Guid channelId)
    {
        if (Find(channelId) is not { } channel)
        {
            return NotFound();
        }

        var now = DateTime.UtcNow;
        return schedules.GetPrograms(channel, now, now.AddDays(1))
            .Select(program => GuideProgram.From(program, libraryManager)).ToList();
    }

    [HttpPost("Rebuild")]
    public ActionResult Rebuild(Guid channelId)
    {
        if (Find(channelId) is not { } channel)
        {
            return NotFound();
        }

        schedules.Rebuild(channel);
        guide.Refresh();
        return NoContent();
    }

    private static ChannelConfiguration? Find(Guid channelId) =>
        Plugin.Instance.Configuration.Channels.FirstOrDefault(channel => channel.Id == channelId);
}
