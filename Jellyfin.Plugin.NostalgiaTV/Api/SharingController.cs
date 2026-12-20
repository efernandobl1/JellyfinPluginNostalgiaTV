using Jellyfin.Plugin.NostalgiaTV.Configuration;
using Jellyfin.Plugin.NostalgiaTV.Sharing;
using MediaBrowser.Common.Api;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Jellyfin.Plugin.NostalgiaTV.Api;

/// <summary>Sharing channels between servers. Nothing here changes the settings: the settings page saves it.</summary>
[ApiController]
[Authorize(Policy = Policies.RequiresElevation)]
[Route("NostalgiaTV")]
public sealed class SharingController(ChannelPackager packager) : ControllerBase
{
    [HttpPost("Export")]
    public ActionResult<ChannelPackage> Export([FromBody] List<ChannelConfiguration> channels) => packager.Export(channels);

    [HttpPost("Import")]
    [RequestSizeLimit(100_000_000)]
    public ActionResult<List<ChannelConfiguration>> Import([FromBody] ChannelPackage package)
    {
        try
        {
            return packager.Import(package);
        }
        catch (InvalidDataException error)
        {
            return BadRequest(error.Message);
        }
    }

    /// <summary>What this server has of everything the channel needs.</summary>
    [HttpPost("Check")]
    public ActionResult<ChannelStatus> Check([FromBody] ChannelConfiguration channel) => packager.Check(channel);
}
