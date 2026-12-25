using Jellyfin.Plugin.NostalgiaTV.LiveTv;
using MediaBrowser.Controller.Drawing;
using MediaBrowser.Controller.Library;
using MediaBrowser.Controller.LiveTv;
using MediaBrowser.Model.Dto;
using MediaBrowser.Model.Entities;
using MediaBrowser.Model.Querying;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.Mvc.Filters;

namespace Jellyfin.Plugin.NostalgiaTV.Api;

/// <summary>
/// Shows the channel in "On now", where Jellyfin only shows the program. Done in the answer of the server, so that it
/// reaches every app; the guide and the pages of the programs stay as they are.
/// </summary>
public sealed class OnNowFilter(ILibraryManager libraryManager, IImageProcessor imageProcessor) : IAsyncActionFilter
{
    private const string TagPrefix = "ntv";
    private const int IdLength = 32;

    public async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        var action = context.ActionDescriptor as ControllerActionDescriptor;
        if (action?.ControllerName == "Image" && ChannelIn(Argument("tag") as string) is { } id && FindChannel(id) is not null)
        {
            // Apps can only ask for an image of the program itself.
            context.ActionArguments["itemId"] = id;
        }

        var executed = await next().ConfigureAwait(false);
        if (action is { ControllerName: "LiveTv", ActionName: "GetRecommendedPrograms" }
            && Argument("isAiring") is true
            && (executed.Result as ObjectResult)?.Value is QueryResult<BaseItemDto> programs)
        {
            foreach (var program in programs.Items)
            {
                if (program.ChannelId is { } channelId && FindChannel(channelId) is { } channel)
                {
                    var logo = channel.GetImageInfo(ImageType.Primary, 0);
                    ShowChannel(
                        program,
                        channel.Name,
                        logo is null ? null : TagFor(channel.Id, imageProcessor.GetImageCacheTag(channel, logo)),
                        logo is { Width: > 0, Height: > 0 } ? (double)logo.Width / logo.Height : null);
                }
            }
        }

        object? Argument(string name) => context.ActionArguments.TryGetValue(name, out var value) ? value : null;
    }

    /// <param name="logoTag">Null if the channel has no logo: then the picture of the program is better than none.</param>
    internal static void ShowChannel(BaseItemDto program, string channelName, string? logoTag, double? logoRatio)
    {
        program.EpisodeTitle = string.IsNullOrEmpty(program.EpisodeTitle) ? program.Name : $"{program.Name} - {program.EpisodeTitle}";
        program.Name = channelName;
        program.IndexNumber = null; // Apps would write "S1:E2" before the name of the series.
        program.ParentIndexNumber = null;
        if (logoTag is not null)
        {
            program.ImageTags = new Dictionary<ImageType, string> { [ImageType.Primary] = logoTag };
            program.ImageBlurHashes = [];
            program.BackdropImageTags = [];
            program.PrimaryImageAspectRatio = logoRatio;
        }
    }

    internal static string TagFor(Guid channelId, string imageTag) => $"{TagPrefix}{channelId:N}{imageTag}";

    internal static Guid? ChannelIn(string? tag) =>
        tag?.Length > TagPrefix.Length + IdLength && tag.StartsWith(TagPrefix, StringComparison.Ordinal)
        && Guid.TryParseExact(tag.AsSpan(TagPrefix.Length, IdLength), "N", out var id) ? id : null;

    private LiveTvChannel? FindChannel(Guid id) =>
        libraryManager.GetItemById(id) is LiveTvChannel channel && NostalgiaLiveTvService.IsOurs(channel) ? channel : null;
}
