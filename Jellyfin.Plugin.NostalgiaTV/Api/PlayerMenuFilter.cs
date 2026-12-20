using Jellyfin.Plugin.NostalgiaTV.LiveTv;
using Jellyfin.Plugin.NostalgiaTV.Streaming;
using MediaBrowser.Controller.Library;
using MediaBrowser.Controller.LiveTv;
using MediaBrowser.Model.Dto;
using MediaBrowser.Model.MediaInfo;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.Mvc.Filters;

namespace Jellyfin.Plugin.NostalgiaTV.Api;

/// <summary>
/// Adds <see cref="PlayerMenu"/> to the answers with which Jellyfin starts a channel, and takes the viewer's choice
/// out of the request: Jellyfin must not look for a subtitle that does not exist.
/// </summary>
public sealed class PlayerMenuFilter(PlayerMenu menu, ILibraryManager libraryManager, IMediaSourceManager mediaSources) : IAsyncActionFilter
{
    public async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        if (context.ActionDescriptor is not ControllerActionDescriptor
            {
                ControllerName: "MediaInfo",
                ActionName: "GetPostedPlaybackInfo" or "OpenLiveStream"
            } action)
        {
            await next().ConfigureAwait(false);
            return;
        }

        var arguments = new RequestArguments(context.ActionArguments);
        var device = ChannelStreamFactory.AppDevice(context.HttpContext);
        if (device is null || !IsOurs(arguments.Get<Guid>("ItemId")))
        {
            await next().ConfigureAwait(false);
            return;
        }

        string? replaced = null;
        if (arguments.Get<int>("SubtitleStreamIndex") is { } index && PlayerMenu.IsOption(index))
        {
            menu.Choose(device, index);
            arguments.Clear("SubtitleStreamIndex");
            if (action.ActionName == "GetPostedPlaybackInfo")
            {
                // Some apps ask for the stream they already have, which keeps the old look.
                replaced = arguments.GetText("LiveStreamId");
                arguments.Clear("LiveStreamId");
                arguments.Clear("MediaSourceId");
            }
        }

        var executed = await next().ConfigureAwait(false);
        foreach (var source in SourcesIn((executed.Result as ObjectResult)?.Value))
        {
            source.MediaStreams = [.. source.MediaStreams.Where(stream => !PlayerMenu.IsOption(stream.Index)), .. menu.TracksFor(device)];
        }

        if (!string.IsNullOrEmpty(replaced))
        {
            await mediaSources.CloseLiveStream(replaced).ConfigureAwait(false);
        }
    }

    private static IReadOnlyList<MediaSourceInfo> SourcesIn(object? answer) => answer switch
    {
        PlaybackInfoResponse playback => playback.MediaSources,
        LiveStreamResponse live => [live.MediaSource],
        _ => []
    };

    private bool IsOurs(Guid? itemId) =>
        itemId is { } id && id != Guid.Empty
        && libraryManager.GetItemById(id) is LiveTvChannel channel
        && Plugin.Instance.Configuration.Channels.Any(item => NostalgiaLiveTvService.ChannelKey(item.Id) == channel.ExternalId);

    /// <summary>
    /// The same values may come in the address or in the body, whose class belongs to the server and is not in its
    /// public packages.
    /// </summary>
    private sealed class RequestArguments(IDictionary<string, object?> arguments)
    {
        private readonly object? _body = arguments.FirstOrDefault(argument => argument.Key is "playbackInfoDto" or "openLiveStreamDto").Value;

        public T? Get<T>(string name)
            where T : struct => Find(name) is T value ? value : null;

        public string? GetText(string name) => Find(name) as string;

        public void Clear(string name)
        {
            arguments.Remove(Key(name));
            if (_body?.GetType().GetProperty(name) is { CanWrite: true } property)
            {
                property.SetValue(_body, null);
            }
        }

        private static string Key(string name) => char.ToLowerInvariant(name[0]) + name[1..];

        private object? Find(string name) =>
            (arguments.TryGetValue(Key(name), out var value) ? value : null) ?? _body?.GetType().GetProperty(name)?.GetValue(_body);
    }
}
