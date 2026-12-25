using Jellyfin.Data.Enums;
using Jellyfin.Plugin.NostalgiaTV.Configuration;
using Jellyfin.Plugin.NostalgiaTV.Scheduling;
using MediaBrowser.Common.Configuration;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Entities.TV;
using MediaBrowser.Controller.Library;
using MediaBrowser.Controller.LiveTv;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace Jellyfin.Plugin.NostalgiaTV.Tests;

public sealed class ScheduleServiceTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("ntv-tests").FullName;
    private readonly ILibraryManager _library = Substitute.For<ILibraryManager>();
    private readonly Dictionary<Guid, List<BaseItem>> _episodes = [];
    private readonly ChannelConfiguration _channel = new() { Id = Guid.NewGuid(), Name = "Prueba" };
    private readonly DateTime _now = DateTime.UtcNow;
    private int _queries;

    public ScheduleServiceTests() =>
        _library.GetItemList(Arg.Any<InternalItemsQuery>()).Returns(call =>
        {
            _queries++;
            var query = call.Arg<InternalItemsQuery>();
            return query.IncludeItemTypes.Contains(BaseItemKind.Episode) ? _episodes[query.AncestorIds[0]] : [];
        });

    public void Dispose() => Directory.Delete(_folder, true);

    [Fact]
    public void Asking_again_does_not_search_the_library_again()
    {
        AddSeries(30);
        AddSeries(30);
        var service = CreateService();
        service.GetPrograms(_channel, _now, _now.AddDays(1));
        var queries = _queries;

        var programs = service.GetPrograms(_channel, _now, _now.AddDays(1));

        Assert.NotEmpty(programs);
        Assert.Equal(queries, _queries);
    }

    [Fact]
    public void New_episodes_are_noticed_and_guide_entries_are_not()
    {
        var series = AddSeries(5);
        var service = CreateService();
        service.GetPrograms(_channel, _now, _now.AddDays(1));
        var queries = _queries;

        Notify(new LiveTvProgram());
        service.GetPrograms(_channel, _now, _now.AddDays(1));
        Assert.Equal(queries, _queries);

        var added = Enumerable.Range(0, 40).Select(_ => AddEpisode(series)).ToList();
        Notify(added[0]);
        var programs = service.GetPrograms(_channel, _now, _now.AddDays(1));
        Assert.Contains(programs, program => added.Exists(episode => episode.Id == program.ItemId));
    }

    [Fact]
    public void Changing_the_seasons_of_a_channel_applies_at_once()
    {
        var series = AddSeries(20);
        var second = Enumerable.Range(0, 20).Select(_ => AddEpisode(series, season: 2).Id).ToHashSet();
        var service = CreateService();
        service.GetPrograms(_channel, _now, _now.AddDays(1));

        _channel.Series[0].Seasons = [2];
        var programs = service.GetPrograms(_channel, _now, _now.AddDays(1)).Where(program => program.StartUtc > DateTime.UtcNow);

        Assert.All(programs, program => Assert.Contains(program.ItemId, second));
    }

    [Fact]
    public void The_schedule_survives_a_restart()
    {
        AddSeries(50);
        var before = CreateService().GetPrograms(_channel, _now, _now.AddDays(1));

        Assert.Equal(before, CreateService().GetPrograms(_channel, _now, _now.AddDays(1)));
    }

    [Fact]
    public void Replacing_a_program_leaves_the_others_on_time()
    {
        AddSeries(50);
        AddSeries(50);
        var service = CreateService();
        var before = service.GetPrograms(_channel, _now, _now.AddDays(1));
        var broken = before[3];
        var middle = broken.StartUtc.AddMinutes(5);

        Assert.True(service.Replace(_channel, broken, middle, _ => true));

        var after = service.GetPrograms(_channel, _now, _now.AddDays(1));
        Assert.Equal(before.Take(3), after.Take(3));
        Assert.Equal(broken with { EndUtc = middle, Card = TimeSpan.Zero }, after[3]);
        Assert.Equal(before.Skip(4), after.Where(program => program.StartUtc >= broken.EndUtc));
        Assert.All(after.Zip(after.Skip(1)), pair => Assert.Equal(pair.First.EndUtc, pair.Second.StartUtc));
        Assert.NotEqual(broken.ItemId, service.GetProgramAt(_channel, middle)!.ItemId);
    }

    [Fact]
    public void A_temporary_channel_announces_nothing_after_its_end_but_goes_on()
    {
        AddSeries(100);
        _channel.ExpiresUtc = _now.AddHours(6);
        var service = CreateService();

        var programs = service.GetPrograms(_channel, _now, _now.AddDays(2));

        Assert.InRange(programs[^1].EndUtc, _now.AddHours(6), _now.AddHours(7));
        Assert.NotNull(service.GetProgramAt(_channel, _now.AddHours(8)));
    }

    [Fact]
    public void Nothing_is_replaced_when_no_file_can_be_read()
    {
        AddSeries(50);
        var service = CreateService();
        var before = service.GetPrograms(_channel, _now, _now.AddDays(1));
        var asked = 0;

        Assert.False(service.Replace(_channel, before[0], _now.AddMinutes(1), _ => ++asked < 0));

        Assert.True(asked <= 10, $"Looked for {asked} files");
        Assert.Equal(before, service.GetPrograms(_channel, _now, _now.AddDays(1)));
    }

    private ScheduleService CreateService()
    {
        var paths = Substitute.For<IApplicationPaths>();
        paths.DataPath.Returns(_folder);
        return new ScheduleService(new ChannelCatalog(_library, new LibraryMatcher(_library)), paths, NullLogger<ScheduleService>.Instance);
    }

    private Series AddSeries(int episodes)
    {
        var series = new Series { Id = Guid.NewGuid(), Name = $"Serie {_episodes.Count}" };
        _episodes[series.Id] = [];
        _library.GetItemById(series.Id).Returns(series);
        for (var index = 0; index < episodes; index++)
        {
            AddEpisode(series);
        }

        _channel.Series.Add(new SeriesSource { ItemId = series.Id, Name = series.Name, IncludeMovies = false });
        return series;
    }

    private Episode AddEpisode(Series series, int season = 1)
    {
        var list = _episodes[series.Id];
        var episode = new Episode
        {
            Id = Guid.NewGuid(), Name = $"Episodio {list.Count}", Path = $"/videos/{list.Count}.mkv", ParentIndexNumber = season, IndexNumber = list.Count,
            RunTimeTicks = TimeSpan.FromMinutes(20 + (list.Count % 4)).Ticks
        };
        list.Add(episode);
        return episode;
    }

    private void Notify(BaseItem item) => _library.ItemAdded += Raise.Event<EventHandler<ItemChangeEventArgs>>(this, new ItemChangeEventArgs { Item = item });
}
