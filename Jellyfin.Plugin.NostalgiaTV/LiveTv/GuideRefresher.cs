using Jellyfin.Plugin.NostalgiaTV.Configuration;
using Jellyfin.Plugin.NostalgiaTV.Scheduling;
using MediaBrowser.Controller.Library;
using MediaBrowser.Model.Entities;
using MediaBrowser.Model.Plugins;
using MediaBrowser.Model.Tasks;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.NostalgiaTV.LiveTv;

/// <summary>Makes Jellyfin reload channels and guide as soon as the settings are saved, and describes the channels in it.</summary>
public sealed class GuideRefresher(ITaskManager taskManager, ScheduleService schedules, ILibraryManager libraryManager, ILogger<GuideRefresher> logger)
    : IHostedService
{
    private Dictionary<Guid, string> _logos = [];

    public Task StartAsync(CancellationToken cancellationToken)
    {
        _logos = LogosOf(Plugin.Instance.Configuration);
        Plugin.Instance.ConfigurationChanged += OnConfigurationChanged;
        taskManager.TaskCompleted += OnTaskCompleted;
        return Task.CompletedTask;
    }

    public Task StopAsync(CancellationToken cancellationToken)
    {
        Plugin.Instance.ConfigurationChanged -= OnConfigurationChanged;
        taskManager.TaskCompleted -= OnTaskCompleted;
        return Task.CompletedTask;
    }

    public void Refresh()
    {
        var task = taskManager.ScheduledTasks.FirstOrDefault(worker => worker.ScheduledTask.Key == "RefreshGuide");
        if (task is not null)
        {
            taskManager.QueueScheduledTask(task.ScheduledTask, new TaskOptions());
        }
    }

    private async void OnConfigurationChanged(object? sender, BasePluginConfiguration configuration)
    {
        try
        {
            var settings = (PluginConfiguration)configuration;
            schedules.RemoveExcept(settings.Channels.Select(channel => channel.Id));
            var before = _logos;
            _logos = LogosOf(settings);
            foreach (var (channelId, logo) in _logos)
            {
                if (before.TryGetValue(channelId, out var old) && old != logo)
                {
                    await ForgetImage(channelId).ConfigureAwait(false);
                }
            }
        }
        catch (Exception error)
        {
            logger.LogError(error, "Could not apply the new settings completely");
        }

        Refresh();
    }

    /// <summary>Live TV services cannot give a channel a description: it is added once the guide has created it.</summary>
    private async void OnTaskCompleted(object? sender, TaskCompletionEventArgs completion)
    {
        if (completion.Task.ScheduledTask.Key != "RefreshGuide")
        {
            return;
        }

        try
        {
            var items = NostalgiaLiveTvService.FindItems(libraryManager);
            foreach (var channel in Plugin.Instance.Configuration.Channels)
            {
                if (items[NostalgiaLiveTvService.ChannelKey(channel.Id)].FirstOrDefault() is { } item && (item.Overview ?? string.Empty) != channel.History)
                {
                    item.Overview = channel.History;
                    await item.UpdateToRepositoryAsync(ItemUpdateType.MetadataEdit, CancellationToken.None).ConfigureAwait(false);
                }
            }
        }
        catch (Exception error)
        {
            logger.LogError(error, "Could not update the description of the channels");
        }
    }

    /// <summary>Jellyfin only takes a channel's logo while it has no image.</summary>
    private async Task ForgetImage(Guid channelId)
    {
        if (NostalgiaLiveTvService.FindItem(libraryManager, channelId) is { } item && item.GetImageInfo(ImageType.Primary, 0) is { } image)
        {
            item.RemoveImage(image);
            await item.UpdateToRepositoryAsync(ItemUpdateType.ImageUpdate, CancellationToken.None).ConfigureAwait(false);
        }
    }

    private static Dictionary<Guid, string> LogosOf(PluginConfiguration settings) =>
        settings.Channels.DistinctBy(channel => channel.Id).ToDictionary(channel => channel.Id, channel => channel.Logo);
}
