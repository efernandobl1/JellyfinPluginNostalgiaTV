using System.Text.Json.Serialization;

namespace Jellyfin.Plugin.NostalgiaTV.Scheduling;

public enum ProgramKind
{
    Episode,
    Special,
    Movie
}

/// <summary>Something a channel may air. A movie of no series uses its own id as <paramref name="SeriesId"/>.</summary>
public sealed record CatalogItem(Guid Id, Guid SeriesId, ProgramKind Kind, TimeSpan Duration, Holiday Holiday = Holiday.None);

/// <param name="Card">The last part of the slot, which announces the next program instead of airing this one.</param>
public sealed record ScheduledProgram(Guid ItemId, Guid SeriesId, ProgramKind Kind, DateTime StartUtc, DateTime EndUtc, int Cycle, TimeSpan Card = default)
{
    /// <summary>When the file itself ends.</summary>
    [JsonIgnore]
    public DateTime CardUtc => EndUtc - Card;
}

/// <summary>How often specials, or movies, may interrupt the regular episodes.</summary>
/// <param name="PerWeek">Monday to Sunday; 0 means no weekly limit.</param>
/// <param name="RestDays">Before the same one airs again.</param>
public sealed record Quota(int PerDay, int PerWeek = 0, int PerSeriesPerDay = int.MaxValue, int RestDays = 0);

/// <param name="Card">How long the announcement between two programs lasts.</param>
public sealed record SelectorRules(Quota Specials, Quota Movies, int NoRepeatHours = 0, bool Seasonal = false, TimeSpan Card = default);

/// <summary>
/// Picks what airs next. Every series has the same chance, whatever its number of episodes, and its own shuffle
/// cycle: nothing repeats until the whole series has aired. Movies share a single cycle. Across cycles a program
/// rests, and avoids the hours at which it aired recently.
/// </summary>
public sealed class ProgramSelector
{
    /// <summary>How long airings must be remembered for the weekday check.</summary>
    public static readonly TimeSpan History = TimeSpan.FromDays(35);

    private static readonly TimeSpan SlotTolerance = TimeSpan.FromHours(2);

    /// <summary>Chance of favoring a holiday episode: enough to notice the season, few enough to last it.</summary>
    private const double HolidayEpisodes = 0.1;

    private readonly Dictionary<ProgramKind, List<CatalogItem>> _catalog;
    private readonly Dictionary<(ProgramKind Kind, Guid SeriesId), Cycle> _cycles = [];
    private readonly Dictionary<(ProgramKind Kind, Guid SeriesId), DateTime> _lastOfGroup = [];
    private readonly Dictionary<Guid, List<DateTime>> _airings = [];
    private readonly Dictionary<(ProgramKind Kind, DateTime Day), int> _airedPerDay = [];
    private readonly Dictionary<(ProgramKind Kind, Guid SeriesId, DateTime Day), int> _airedPerSeries = [];
    private readonly SelectorRules _rules;
    private readonly TimeZoneInfo _timeZone;
    private readonly Random _random;
    private Guid _lastItemId;
    private Guid _lastSeriesId;

    public ProgramSelector(
        IReadOnlyCollection<CatalogItem> catalog,
        IEnumerable<ScheduledProgram> history,
        SelectorRules rules,
        TimeZoneInfo timeZone,
        Random random)
    {
        if (catalog.Count == 0)
        {
            throw new ArgumentException("At least one program is required.", nameof(catalog));
        }

        _catalog = catalog.GroupBy(item => item.Kind).ToDictionary(group => group.Key, group => group.ToList());
        _rules = rules;
        _timeZone = timeZone;
        _random = random;
        foreach (var program in history.OrderBy(program => program.StartUtc))
        {
            Remember(program);
        }
    }

    /// <summary>What shares a shuffle cycle: the episodes, or the specials, of a series; or all the movies.</summary>
    public static (ProgramKind Kind, Guid SeriesId) GroupOf(ProgramKind kind, Guid seriesId) =>
        (kind, kind == ProgramKind.Movie ? Guid.Empty : seriesId);

    public TimeSpan ShortestDuration => _catalog.Values.SelectMany(items => items).Min(item => item.Duration);

    /// <param name="reserved">Items with a planned airing soon: chosen only if there is nothing else.</param>
    /// <param name="room">Time until the next planned program; something that fits is preferred.</param>
    public ScheduledProgram Next(DateTime startUtc, IReadOnlySet<Guid>? reserved = null, TimeSpan? room = null)
    {
        var limit = room ?? TimeSpan.MaxValue;
        var kind = ChooseKind(startUtc, limit);
        return Air(ChooseItem(kind, startUtc, reserved, limit), startUtc);
    }

    /// <summary>Airs an item chosen by somebody else; it counts as played like any other.</summary>
    /// <param name="cutUtc">When it must have ended, even if the file is longer.</param>
    /// <param name="cardUntilUtc">The announcement is left out if it would go beyond this moment.</param>
    public ScheduledProgram Air(CatalogItem item, DateTime startUtc, DateTime? cutUtc = null, DateTime? cardUntilUtc = null)
    {
        var end = startUtc + item.Duration;
        if (cutUtc < end)
        {
            end = cutUtc.Value;
        }

        var limit = cutUtc ?? cardUntilUtc;
        var card = limit is null || end + _rules.Card <= limit ? _rules.Card : TimeSpan.Zero;
        var program = new ScheduledProgram(item.Id, item.SeriesId, item.Kind, startUtc, end + card, _cycles.GetValueOrDefault(GroupOf(item))?.Number ?? 1, card);
        Remember(program);
        return program;
    }

    private ProgramKind ChooseKind(DateTime startUtc, TimeSpan room)
    {
        if (!_catalog.TryGetValue(ProgramKind.Episode, out var episodes))
        {
            // A channel made only of specials and movies has no daily limits.
            var all = _catalog.Values.SelectMany(items => items).ToList();
            return all[_random.Next(all.Count)].Kind;
        }

        var local = ToLocal(startUtc);
        var tomorrow = local.Date.AddDays(1);
        var nextMonday = tomorrow.AddDays((8 - (int)tomorrow.DayOfWeek) % 7);
        var average = Average(episodes);
        ProgramKind[] extras = [ProgramKind.Special, ProgramKind.Movie];
        _random.Shuffle(extras);
        foreach (var kind in extras)
        {
            // Sequential sampling: spreads each quota evenly over random moments of the day, and of the week.
            var quota = QuotaOf(kind);
            var chance = Chance(quota.PerDay - _airedPerDay.GetValueOrDefault((kind, local.Date)), tomorrow - local);
            if (quota.PerWeek > 0)
            {
                var airedThisWeek = Enumerable.Range(1, 7).Sum(days => _airedPerDay.GetValueOrDefault((kind, nextMonday.AddDays(-days))));
                chance = Math.Min(chance, Chance(quota.PerWeek - airedThisWeek, nextMonday - local));
            }

            if (chance > 0 && RestedExtras(kind, startUtc).Any(item => item.Duration <= room) && _random.NextDouble() < chance)
            {
                return kind;
            }
        }

        return ProgramKind.Episode;

        double Chance(int remaining, TimeSpan left) => remaining / Math.Max(1, left / average);
    }

    private CatalogItem ChooseItem(ProgramKind kind, DateTime startUtc, IReadOnlySet<Guid>? reserved, TimeSpan room)
    {
        var all = _catalog[kind];
        var limited = kind != ProgramKind.Episode && _catalog.ContainsKey(ProgramKind.Episode);
        var allowed = limited ? RestedExtras(kind, startUtc).ToList() : all;

        // A series too short to wait this long sits out until its episodes have rested.
        var rotation = TimeSpan.FromTicks(all.Sum(item => item.Duration.Ticks));
        var noRepeat = TimeSpan.FromHours(_rules.NoRepeatHours);
        var rest = noRepeat < rotation * 0.8 ? noRepeat : rotation / 2;
        var rested = allowed.Where(item => LastAiring(item) is not { } last || startUtc - last >= rest).ToList();
        if (rested.Count == 0)
        {
            rested = [.. allowed.OrderBy(LastAiring).Take(Math.Max(1, allowed.Count / 4))];
        }

        // What each series has not aired in its cycle, or all of it when the cycle is over.
        var pool = rested.GroupBy(GroupOf).SelectMany(group => Prefer([.. group], item => !HasPlayed(item))).ToList();
        pool = Prefer(pool, item => item.Duration <= room);
        pool = Prefer(pool, item => reserved?.Contains(item.Id) != true);
        pool = Prefer(pool, item => item.Id != _lastItemId);
        var holiday = _rules.Seasonal ? Holidays.At(ToLocal(startUtc)) : Holiday.None;
        if (holiday != Holiday.None && kind != ProgramKind.Episode)
        {
            pool = Prefer(pool, item => item.Holiday == holiday);
        }

        pool = Prefer(pool, item => item.SeriesId != _lastSeriesId);

        var penalties = pool.ToLookup(item => SameSlotCount(item, startUtc));
        pool = ChooseGroup([.. penalties[penalties.Min(group => group.Key)]]);
        if (holiday != Holiday.None && kind == ProgramKind.Episode && _random.NextDouble() < HolidayEpisodes)
        {
            pool = Prefer(pool, item => item.Holiday == holiday);
        }

        var chosen = pool[_random.Next(pool.Count)];
        if (HasPlayed(chosen))
        {
            var key = GroupOf(chosen);
            _cycles[key] = new Cycle(_cycles[key].Number + 1);
        }

        return chosen;
    }

    /// <summary>
    /// Picks a series first, so that one with 600 episodes airs as often as one with 20: at random among the half
    /// that has waited the longest. Then leaves out the half of its episodes that aired last.
    /// </summary>
    private List<CatalogItem> ChooseGroup(List<CatalogItem> pool)
    {
        var groups = pool.GroupBy(GroupOf).ToArray();
        _random.Shuffle(groups);
        var waiting = groups.OrderBy(group => _lastOfGroup.GetValueOrDefault(group.Key)).Take((groups.Length + 1) / 2).ToList();
        var chosen = waiting[_random.Next(waiting.Count)];

        var whole = _catalog[chosen.Key.Kind].Where(item => GroupOf(item) == chosen.Key).ToList();
        var recent = whole.Where(item => LastAiring(item) is not null).OrderByDescending(LastAiring).Take(whole.Count / 2).Select(item => item.Id).ToHashSet();
        return Prefer([.. chosen], item => !recent.Contains(item.Id));
    }

    private bool HasPlayed(CatalogItem item) => _cycles.TryGetValue(GroupOf(item), out var cycle) && cycle.Played.Contains(item.Id);

    private static (ProgramKind Kind, Guid SeriesId) GroupOf(CatalogItem item) => GroupOf(item.Kind, item.SeriesId);

    /// <summary>Airings around this hour during the last 3 days, or on this weekday during the whole history.</summary>
    private int SameSlotCount(CatalogItem item, DateTime startUtc)
    {
        if (!_airings.TryGetValue(item.Id, out var airings))
        {
            return 0;
        }

        var now = ToLocal(startUtc);
        return airings.Count(airing =>
        {
            var age = startUtc - airing;
            if (age > History)
            {
                return false;
            }

            // Distance to the nearest multiple of a day (or week), so slots also match across midnight.
            var sinceLocal = now - ToLocal(airing);
            return (age <= TimeSpan.FromDays(3) + SlotTolerance && DistanceToMultiple(sinceLocal, TimeSpan.FromDays(1)) <= SlotTolerance)
                || DistanceToMultiple(sinceLocal, TimeSpan.FromDays(7)) <= SlotTolerance;
        });
    }

    private Quota QuotaOf(ProgramKind kind) => kind == ProgramKind.Movie ? _rules.Movies : _rules.Specials;

    /// <summary>Specials or movies that rested enough and whose series has not filled its day.</summary>
    private IEnumerable<CatalogItem> RestedExtras(ProgramKind kind, DateTime startUtc)
    {
        var quota = QuotaOf(kind);
        var today = ToLocal(startUtc).Date;
        return _catalog.GetValueOrDefault(kind, [])
            .Where(item => LastAiring(item) is not { } last || startUtc - last >= TimeSpan.FromDays(quota.RestDays))
            .Where(item => _airedPerSeries.GetValueOrDefault((kind, item.SeriesId, today)) < quota.PerSeriesPerDay);
    }

    private void Remember(ScheduledProgram program)
    {
        var group = GroupOf(program.Kind, program.SeriesId);
        if (!_cycles.TryGetValue(group, out var cycle) || cycle.Number < program.Cycle)
        {
            _cycles[group] = cycle = new Cycle(program.Cycle);
        }

        if (cycle.Number == program.Cycle)
        {
            cycle.Played.Add(program.ItemId);
        }

        if (!_airings.TryGetValue(program.ItemId, out var airings))
        {
            _airings[program.ItemId] = airings = [];
        }

        airings.Add(program.StartUtc);
        _lastOfGroup[group] = program.StartUtc;
        var day = (program.Kind, ToLocal(program.StartUtc).Date);
        _airedPerDay[day] = _airedPerDay.GetValueOrDefault(day) + 1;
        var series = (program.Kind, program.SeriesId, day.Date);
        _airedPerSeries[series] = _airedPerSeries.GetValueOrDefault(series) + 1;
        _lastItemId = program.ItemId;
        _lastSeriesId = program.SeriesId;
    }

    private DateTime? LastAiring(CatalogItem item) => _airings.TryGetValue(item.Id, out var airings) ? airings[^1] : null;

    private DateTime ToLocal(DateTime utc) => TimeZoneInfo.ConvertTimeFromUtc(utc, _timeZone);

    private static TimeSpan Average(List<CatalogItem> items) => TimeSpan.FromTicks((long)items.Average(item => item.Duration.Ticks));

    private static TimeSpan DistanceToMultiple(TimeSpan value, TimeSpan period)
    {
        var remainder = value.Ticks % period.Ticks;
        return TimeSpan.FromTicks(Math.Min(remainder, period.Ticks - remainder));
    }

    private static List<CatalogItem> Prefer(List<CatalogItem> items, Func<CatalogItem, bool> condition)
    {
        var preferred = items.Where(condition).ToList();
        return preferred.Count > 0 ? preferred : items;
    }

    private sealed record Cycle(int Number)
    {
        public HashSet<Guid> Played { get; } = [];
    }
}
