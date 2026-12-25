using Jellyfin.Plugin.NostalgiaTV.Api;
using Jellyfin.Plugin.NostalgiaTV.LiveTv;
using Jellyfin.Plugin.NostalgiaTV.Scheduling;
using Jellyfin.Plugin.NostalgiaTV.Sharing;
using Jellyfin.Plugin.NostalgiaTV.Streaming;
using Jellyfin.Plugin.NostalgiaTV.Web;
using MediaBrowser.Controller;
using MediaBrowser.Controller.LiveTv;
using MediaBrowser.Controller.Plugins;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;

namespace Jellyfin.Plugin.NostalgiaTV;

public sealed class PluginServiceRegistrator : IPluginServiceRegistrator
{
    public void RegisterServices(IServiceCollection serviceCollection, IServerApplicationHost applicationHost)
    {
        serviceCollection.AddHttpContextAccessor();
        serviceCollection.AddSingleton<LibraryMatcher>();
        serviceCollection.AddSingleton<ChannelPackager>();
        serviceCollection.AddSingleton<ChannelCatalog>();
        serviceCollection.AddSingleton<ScheduleService>();
        serviceCollection.AddSingleton<PlayerMenu>();
        serviceCollection.AddSingleton<PlayerMenuFilter>();
        serviceCollection.AddSingleton<OnNowFilter>();
        serviceCollection.Configure<MvcOptions>(options =>
        {
            options.Filters.AddService<PlayerMenuFilter>();
            options.Filters.AddService<OnNowFilter>();
        });
        serviceCollection.AddSingleton<LogoFiles>();
        serviceCollection.AddSingleton<ChannelStreamFactory>();
        serviceCollection.AddSingleton<ILiveTvService, NostalgiaLiveTvService>();
        serviceCollection.AddSingleton<IStartupFilter, WebClientExtension>();
        serviceCollection.AddSingleton<GuideRefresher>();
        serviceCollection.AddHostedService(provider => provider.GetRequiredService<GuideRefresher>());
        serviceCollection.AddSingleton<TemporaryChannels>();
        serviceCollection.AddHostedService(provider => provider.GetRequiredService<TemporaryChannels>());
        serviceCollection.AddHostedService<WatchTracker>();
    }
}
