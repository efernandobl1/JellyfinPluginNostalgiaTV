using Jellyfin.Plugin.NostalgiaTV.Scheduling;

namespace Jellyfin.Plugin.NostalgiaTV.Tests;

public class ProgramSelectorTests
{
    private static readonly DateTime Start = new(2026, 1, 5, 0, 0, 0, DateTimeKind.Utc);
    private static readonly SelectorRules Rules = new(new Quota(PerDay: 2, RestDays: 14), new Quota(PerDay: 1, RestDays: 14));

    [Fact]
    public void Nothing_repeats_until_every_episode_has_aired()
    {
        var programs = Run(Episodes(300), days: 12);

        foreach (var cycle in programs.GroupBy(program => program.Cycle))
        {
            Assert.Equal(cycle.Count(), cycle.Select(program => program.ItemId).Distinct().Count());
        }

        Assert.Equal(300, programs.Count(program => program.Cycle == 1));
        Assert.True(programs.Max(program => program.Cycle) >= 2);
    }

    [Fact]
    public void Episodes_rest_between_cycles()
    {
        var programs = Run(Episodes(300), days: 40);

        // One full rotation is 4.6 days.
        Assert.All(GapsBetweenRepeats(programs), gap => Assert.True(gap >= TimeSpan.FromDays(2), $"Repeated after {gap}"));
    }

    [Fact]
    public void Episodes_do_not_settle_on_a_weekday_and_hour()
    {
        // 336 half-hour episodes fill exactly one week: the worst case for "every Tuesday at 9".
        var catalog = Enumerable.Range(0, 336).Select(_ => Item(ProgramKind.Episode, TimeSpan.FromMinutes(30))).ToList();
        var programs = Run(catalog, days: 70);

        var sameSlot = programs.GroupBy(program => program.ItemId)
            .SelectMany(group => group.Zip(group.Skip(1)))
            .Count(pair => pair.Second.StartUtc - pair.First.StartUtc == TimeSpan.FromDays(7));
        Assert.True(sameSlot <= programs.Count / 200, $"{sameSlot} of {programs.Count} aired exactly a week later");
    }

    [Fact]
    public void Daily_quotas_and_rest_are_respected()
    {
        var catalog = Episodes(300);
        catalog.AddRange(Enumerable.Range(0, 40).Select(_ => Item(ProgramKind.Special, TimeSpan.FromMinutes(25))));
        catalog.AddRange(Enumerable.Range(0, 3).Select(_ => Item(ProgramKind.Movie, TimeSpan.FromMinutes(90))));
        var programs = Run(catalog, days: 60);

        foreach (var day in programs.GroupBy(program => program.StartUtc.Date))
        {
            Assert.True(day.Count(program => program.Kind == ProgramKind.Special) <= 2);
            Assert.True(day.Count(program => program.Kind == ProgramKind.Movie) <= 1);
        }

        var extras = programs.Where(program => program.Kind != ProgramKind.Episode).ToList();
        Assert.All(GapsBetweenRepeats(extras), gap => Assert.True(gap >= TimeSpan.FromDays(14)));
        Assert.True(extras.Count(program => program.Kind == ProgramKind.Movie) >= 9);
        Assert.True(extras.Count(program => program.Kind == ProgramKind.Special) >= 90);
    }

    [Fact]
    public void A_single_movie_airs_three_times_a_week_on_different_days()
    {
        var catalog = Episodes(300);
        catalog.Add(Item(ProgramKind.Movie, TimeSpan.FromMinutes(90)));
        var programs = Run(catalog, days: 140, rules: new SelectorRules(new Quota(0), new Quota(PerDay: 1, PerWeek: 3, RestDays: 1)));

        // Start is a Monday.
        var movies = programs.Where(program => program.Kind == ProgramKind.Movie).ToList();
        Assert.All(movies.GroupBy(program => (int)(program.StartUtc - Start).TotalDays / 7), week => Assert.InRange(week.Count(), 1, 3));
        Assert.All(movies.GroupBy(program => program.StartUtc.Date), day => Assert.Single(day));
        Assert.True(movies.Count >= 20 * 3 * 0.8, $"{movies.Count} in 20 weeks");
        Assert.True(movies.Select(program => program.StartUtc.DayOfWeek).Distinct().Count() >= 6);
    }

    [Fact]
    public void A_series_does_not_exceed_its_daily_specials()
    {
        var series = Guid.NewGuid();
        var catalog = Episodes(300);
        catalog.AddRange(Enumerable.Range(0, 60).Select(_ => new CatalogItem(Guid.NewGuid(), series, ProgramKind.Special, TimeSpan.FromMinutes(22))));
        var programs = Run(catalog, days: 20, rules: new SelectorRules(new Quota(PerDay: 5, PerSeriesPerDay: 2), new Quota(0)));

        var days = programs.Where(program => program.Kind == ProgramKind.Special).GroupBy(program => program.StartUtc.Date).ToList();
        Assert.True(days.Count >= 19);
        Assert.All(days, day => Assert.InRange(day.Count(), 1, 2));
    }

    [Fact]
    public void Nothing_repeats_within_the_configured_hours()
    {
        // The whole channel lasts 33 hours: without the rule, some would return after 17.
        var programs = Run(Episodes(90), days: 30, rules: new SelectorRules(new Quota(0), new Quota(0), NoRepeatHours: 24));

        Assert.All(GapsBetweenRepeats(programs), gap => Assert.True(gap >= TimeSpan.FromHours(24), $"Repeated after {gap}"));
    }

    [Theory]
    [InlineData(12, Holiday.Christmas)]
    [InlineData(10, Holiday.Halloween)]
    public void Holiday_specials_lead_their_month(int month, Holiday expected)
    {
        var catalog = Episodes(300);
        catalog.AddRange(Enumerable.Range(0, 60).Select(index => Item(ProgramKind.Special, TimeSpan.FromMinutes(22)) with { Holiday = (Holiday)(index % 3) }));
        var rules = new SelectorRules(new Quota(PerDay: 1), new Quota(0), Seasonal: true);
        var programs = Run(catalog, days: 15, rules: rules, start: new DateTime(2026, month, 1, 0, 0, 0, DateTimeKind.Utc));

        var holidays = catalog.ToDictionary(item => item.Id, item => item.Holiday);
        Assert.All(programs.Where(program => program.Kind == ProgramKind.Special), program => Assert.Equal(expected, holidays[program.ItemId]));
    }

    [Theory]
    [InlineData("Treehouse of Horror V", Holiday.Halloween)]
    [InlineData("La casita del horror V", Holiday.Halloween)]
    [InlineData("Especial de Navidad", Holiday.Christmas)]
    [InlineData("Simpsons Roasting on an Open Fire", Holiday.None)]
    public void Holidays_are_recognized_by_title(string title, Holiday expected) => Assert.Equal(expected, Holidays.Of([title, null]));

    [Fact]
    public void A_movie_channel_plays_around_the_clock()
    {
        var catalog = Enumerable.Range(0, 5).Select(_ => Item(ProgramKind.Movie, TimeSpan.FromMinutes(90))).ToList();
        var programs = Run(catalog, days: 10);

        Assert.All(programs.Zip(programs.Skip(1)), pair => Assert.NotEqual(pair.First.ItemId, pair.Second.ItemId));
    }

    [Fact]
    public void A_single_episode_still_fills_the_channel() => Assert.True(Run(Episodes(1), days: 1).Count > 60);

    [Fact]
    public void The_same_series_rarely_airs_twice_in_a_row()
    {
        var catalog = Episodes(100).Concat(Episodes(100)).Concat(Episodes(100)).ToList();
        var programs = Run(catalog, days: 4);

        var consecutive = programs.Zip(programs.Skip(1)).Count(pair => pair.First.SeriesId == pair.Second.SeriesId);
        Assert.True(consecutive < programs.Count / 10, $"{consecutive} of {programs.Count}");
    }

    [Fact]
    public void Every_series_airs_as_often_whatever_its_length()
    {
        int[] lengths = [10, 13, 26, 52, 100, 300, 600, 20, 40, 80];
        var catalog = lengths.SelectMany(Episodes).ToList();
        var programs = Run(catalog, days: 60, rules: new SelectorRules(new Quota(0), new Quota(0), NoRepeatHours: 24));

        var fair = programs.Count / (double)lengths.Length;
        Assert.All(programs.GroupBy(program => program.SeriesId), series => Assert.InRange(series.Count(), fair * 0.85, fair * 1.1));
        Assert.All(GapsBetweenRepeats(programs), gap => Assert.True(gap >= TimeSpan.FromHours(24), $"Repeated after {gap}"));
        foreach (var cycle in programs.GroupBy(program => (program.SeriesId, program.Cycle)))
        {
            Assert.Equal(cycle.Count(), cycle.Select(program => program.ItemId).Distinct().Count());
        }
    }

    [Fact]
    public void A_series_too_short_for_the_rest_sits_out()
    {
        var shortSeries = Episodes(3);
        var programs = Run([.. shortSeries, .. Episodes(400)], days: 20, rules: new SelectorRules(new Quota(0), new Quota(0), NoRepeatHours: 24));

        Assert.All(GapsBetweenRepeats(programs), gap => Assert.True(gap >= TimeSpan.FromHours(24), $"Repeated after {gap}"));
        Assert.True(programs.Count(program => program.SeriesId == shortSeries[0].SeriesId) >= 40);
    }

    [Fact]
    public void A_restart_continues_the_same_cycle()
    {
        var catalog = Episodes(200);
        var before = Run(catalog, days: 1);
        var after = Run(catalog, days: 1, before);

        Assert.Empty(before.Select(program => program.ItemId).Intersect(after.Select(program => program.ItemId)));
    }

    private static List<ScheduledProgram> Run(List<CatalogItem> catalog, int days, List<ScheduledProgram>? history = null, SelectorRules? rules = null, DateTime? start = null)
    {
        var selector = new ProgramSelector(catalog, history ?? [], rules ?? Rules, TimeZoneInfo.Utc, new Random(7));
        var programs = new List<ScheduledProgram>();
        var cursor = history is { Count: > 0 } ? history[^1].EndUtc : start ?? Start;
        var end = cursor.AddDays(days);
        while (cursor < end)
        {
            programs.Add(selector.Next(cursor));
            cursor = programs[^1].EndUtc;
        }

        return programs;
    }

    private static IEnumerable<TimeSpan> GapsBetweenRepeats(IEnumerable<ScheduledProgram> programs) =>
        programs.GroupBy(program => program.ItemId)
            .SelectMany(group => group.Zip(group.Skip(1), (first, second) => second.StartUtc - first.StartUtc));

    private static List<CatalogItem> Episodes(int count)
    {
        var series = Guid.NewGuid();
        return Enumerable.Range(0, count).Select(_ => new CatalogItem(Guid.NewGuid(), series, ProgramKind.Episode, TimeSpan.FromMinutes(22))).ToList();
    }

    private static CatalogItem Item(ProgramKind kind, TimeSpan duration)
    {
        var id = Guid.NewGuid();
        return new CatalogItem(id, id, kind, duration);
    }
}
