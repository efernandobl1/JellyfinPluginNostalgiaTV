using Jellyfin.Plugin.NostalgiaTV.Configuration;
using Jellyfin.Plugin.NostalgiaTV.LiveTv;
using Jellyfin.Plugin.NostalgiaTV.Scheduling;
using MediaBrowser.Controller.Entities.TV;

namespace Jellyfin.Plugin.NostalgiaTV.Tests;

public class WatchingTests
{
    private static readonly DateTime Start = new(2026, 1, 5, 12, 0, 0, DateTimeKind.Utc);
    private static readonly TimeSpan Length = TimeSpan.FromMinutes(20);

    private readonly Guid _channel = Guid.NewGuid();
    private readonly Guid _user = Guid.NewGuid();
    private readonly List<ScheduledProgram> _programs = [.. Enumerable.Range(0, 5).Select(slot =>
        new ScheduledProgram(Guid.NewGuid(), Guid.NewGuid(), ProgramKind.Episode, Start + (Length * slot), Start + (Length * (slot + 1)), 1))];

    private readonly WatchLedger _ledger;
    private readonly List<Guid> _seen = [];

    public WatchingTests() => _ledger = new WatchLedger(
        (_, utc) => _programs.Find(program => program.StartUtc <= utc && program.EndUtc > utc), _ => Length);

    [Fact]
    public void Watching_a_program_counts_once()
    {
        Watch(0, 45);

        Assert.Equal([_programs[0].ItemId, _programs[1].ItemId], _seen);
    }

    [Fact]
    public void Passing_by_does_not_count()
    {
        Watch(10, 30);

        Assert.Empty(_seen);
    }

    [Fact]
    public void Leaving_and_coming_back_adds_up()
    {
        Watch(0, 8, "first");
        Watch(9, 18, "second");

        Assert.Equal([_programs[0].ItemId], _seen);
    }

    [Fact]
    public void After_a_pause_the_viewer_is_behind_the_schedule()
    {
        Watch(0, 10, end: false);
        Report(10, paused: true);
        Report(25, paused: false); // The schedule is already in the second program, and the viewer in the middle of the first.
        Watch(25, 34);

        Assert.Equal([_programs[0].ItemId], _seen);
    }

    [Fact]
    public void An_app_that_stops_reporting_does_not_count()
    {
        Report(0);
        Report(19);

        Assert.Empty(_seen);
    }

    [Fact]
    public void Everybody_in_the_session_has_seen_it()
    {
        var guest = Guid.NewGuid();
        List<Guid> users = [];
        for (var second = 0; second <= 20 * 60; second += 10)
        {
            users.AddRange(_ledger.Add(new WatchReport("tv", null, _channel, [_user, guest], false, false, Start.AddSeconds(second))).Select(seen => seen.UserId));
        }

        Assert.Equal([_user, guest], users);
    }

    [Fact]
    public void The_queue_of_a_series_lasts_a_day_without_repeating()
    {
        List<CatalogItem> Episodes(int count, int minutes) =>
            [.. Enumerable.Range(0, count).Select(_ => new CatalogItem(Guid.NewGuid(), _channel, ProgramKind.Episode, TimeSpan.FromMinutes(minutes)))];

        var queue = SeriesQueue.Create(Episodes(300, 22), new Random(1));
        Assert.Equal(66, queue.Count); // 24.2 hours
        Assert.Equal(66, queue.Distinct().Count());
        Assert.Equal(10, SeriesQueue.Create(Episodes(10, 22), new Random(1)).Count);
        Assert.Equal(SeriesQueue.MaximumEpisodes, SeriesQueue.Create(Episodes(500, 5), new Random(1)).Count);
    }

    [Fact]
    public void A_temporary_channel_gets_a_free_number_and_the_language_of_the_others()
    {
        var series = new Series { Id = Guid.NewGuid(), Name = "Bob Esponja" };
        var other = new ChannelConfiguration { Number = 4, AudioPreference = "spa" };
        var same = new ChannelConfiguration { Number = 2, AudioPreference = "latino", Series = [new SeriesSource { ItemId = series.Id }] };

        var channel = TemporaryChannels.Create(series, [other, same]);

        Assert.Equal(("Bob Esponja", 5, "latino"), (channel.Name, channel.Number, channel.AudioPreference));
        var source = Assert.Single(channel.Series);
        Assert.Equal((series.Id, true, false, false), (source.ItemId, source.IncludeEpisodes, source.IncludeSpecials, source.IncludeMovies));
    }

    private void Watch(int fromMinute, int toMinute, string play = "play", bool end = true)
    {
        for (var second = fromMinute * 60; second <= toMinute * 60; second += 10)
        {
            Report(second / 60d, play: play, ended: end && second == toMinute * 60);
        }
    }

    private void Report(double minute, bool paused = false, string play = "play", bool ended = false) =>
        _seen.AddRange(_ledger.Add(new WatchReport("tv", play, _channel, [_user], paused, ended, Start.AddMinutes(minute))).Select(seen => seen.ItemId));
}
