using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Jellyfin.Plugin.NostalgiaTV.Configuration;
using Jellyfin.Plugin.NostalgiaTV.Sharing;
using MediaBrowser.Common.Configuration;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.NostalgiaTV.Scheduling;

/// <summary>Generates, remembers and serves what each channel airs. One JSON file per channel.</summary>
public sealed class ScheduleService(ChannelCatalog library, IApplicationPaths paths, ILogger<ScheduleService> logger)
{
    private static readonly TimeSpan MaximumHorizon = TimeSpan.FromDays(15);
    private static readonly TimeSpan Card = TimeSpan.FromSeconds(8);

    private readonly Lock _lock = new();
    private readonly Dictionary<Guid, ChannelSchedule> _schedules = [];
    private readonly string _folder = Path.Combine(paths.DataPath, "nostalgiatv");

    /// <summary>Programs in a range. Rebuilds what has not aired yet if the channel or its library changed.</summary>
    public IReadOnlyList<ScheduledProgram> GetPrograms(ChannelConfiguration channel, DateTime fromUtc, DateTime toUtc)
    {
        // Whoever is still watching a temporary channel does not see it stop, but it announces nothing beyond its end.
        toUtc = channel.ExpiresUtc is { } end && end < toUtc ? end : toUtc;
        lock (_lock)
        {
            return Update(channel, toUtc, rebuild: false).Programs
                .Where(program => program.EndUtc > fromUtc && program.StartUtc < toUtc).ToList();
        }
    }

    public ScheduledProgram? GetProgramAt(ChannelConfiguration channel, DateTime utc)
    {
        lock (_lock)
        {
            // The library is only consulted when the stored schedule runs out: the guide stays truthful.
            return Find(Load(channel.Id), utc) ?? Find(Update(channel, utc.AddDays(1), rebuild: false), utc);
        }

        static ScheduledProgram? Find(ChannelSchedule schedule, DateTime utc) =>
            schedule.Programs.FirstOrDefault(program => program.StartUtc <= utc && program.EndUtc > utc);
    }

    /// <summary>Gives a channel that has not aired yet the programming it was shared with.</summary>
    public void Adopt(Guid channelId, SharedSchedule plan)
    {
        lock (_lock)
        {
            Save(channelId, _schedules[channelId] = new ChannelSchedule { Plan = plan });
        }
    }

    /// <summary>Reshuffles everything after the program on air, shared programming included.</summary>
    public void Rebuild(ChannelConfiguration channel)
    {
        lock (_lock)
        {
            Load(channel.Id).Plan = null;
            Update(channel, DateTime.UtcNow.AddDays(1), rebuild: true);
        }
    }

    /// <summary>
    /// Airs something else in what remains of a program that cannot be played. The rest of the schedule does not move.
    /// </summary>
    /// <returns>False if there is nothing else to air.</returns>
    public bool Replace(ChannelConfiguration channel, ScheduledProgram program, DateTime utc, Func<Guid, bool> canPlay)
    {
        List<CatalogItem> catalog;
        HashSet<Guid> nearby;
        lock (_lock)
        {
            catalog = [.. library.Load(channel).Where(item => item.Id != program.ItemId)];
            nearby = [.. Load(channel.Id).Programs
                .Where(other => other.EndUtc > utc.AddDays(-1) && other.StartUtc < utc.AddDays(1)).Select(other => other.ItemId)];
        }

        // Outside the lock: a disk that does not answer must not stop the other channels.
        var substitutes = SlotFiller.Fill(catalog, nearby, utc, program.EndUtc, canPlay, Random.Shared);
        if (substitutes.Count == 0)
        {
            return false;
        }

        lock (_lock)
        {
            var schedule = Load(channel.Id);
            var index = schedule.Programs.IndexOf(program);
            if (index < 0)
            {
                return true; // The schedule changed in the meantime, so there is something else already.
            }

            var cycles = schedule.Programs.GroupBy(other => ProgramSelector.GroupOf(other.Kind, other.SeriesId))
                .ToDictionary(group => group.Key, group => group.Where(other => other.StartUtc <= utc).Select(other => other.Cycle).DefaultIfEmpty(1).Max());
            schedule.Programs.RemoveAt(index);
            schedule.Programs.InsertRange(index, substitutes.Select(entry => new ScheduledProgram(
                entry.Item.Id, entry.Item.SeriesId, entry.Item.Kind, entry.StartUtc, entry.EndUtc,
                cycles.GetValueOrDefault(ProgramSelector.GroupOf(entry.Item.Kind, entry.Item.SeriesId), 1))));
            if (utc > program.StartUtc)
            {
                schedule.Programs.Insert(index, program with { EndUtc = utc, Card = TimeSpan.Zero });
            }

            Save(channel.Id, schedule);
            return true;
        }
    }

    public void RemoveExcept(IEnumerable<Guid> channelIds)
    {
        var keep = channelIds.ToHashSet();
        lock (_lock)
        {
            if (!Directory.Exists(_folder))
            {
                return;
            }

            foreach (var file in Directory.GetFiles(_folder, "*.json"))
            {
                if (Guid.TryParse(Path.GetFileNameWithoutExtension(file), out var id) && !keep.Contains(id))
                {
                    File.Delete(file);
                    _schedules.Remove(id);
                }
            }
        }
    }

    private ChannelSchedule Update(ChannelConfiguration channel, DateTime untilUtc, bool rebuild)
    {
        var now = DateTime.UtcNow;
        var schedule = Load(channel.Id);
        var catalog = library.Load(channel);
        var rules = RulesOf(channel);
        if (schedule.Signed is not { } signed || signed.Catalog != catalog || signed.Rules != rules)
        {
            // The catalog is the same object while nothing changes, and signing thousands of episodes is most of the work of a request.
            schedule.Signed = signed = (catalog, rules, Signature(rules, catalog));
        }

        var signature = signed.Signature;
        var changed = false;

        if (rebuild || signature != schedule.Signature)
        {
            var available = catalog.Select(item => item.Id).ToHashSet();
            schedule.Programs.RemoveAll(program => program.StartUtc > now || (program.EndUtc > now && !available.Contains(program.ItemId)));
            schedule.Signature = signature;
            changed = true;
        }

        var limit = now + MaximumHorizon;
        var until = untilUtc < limit ? untilUtc : limit;
        var cursor = schedule.Programs.Count > 0 && schedule.Programs[^1].EndUtc > now ? schedule.Programs[^1].EndUtc : now;
        if (catalog.Count == 0)
        {
            logger.LogWarning("Channel {Channel} has nothing playable", channel.Name);
        }
        else if (cursor < until)
        {
            var selector = new ProgramSelector(catalog, schedule.Programs, rules, TimeZoneInfo.Local, Random.Shared);
            var planned = Planned(schedule, channel, catalog, now);
            var follower = new PlanFollower(selector, planned);
            if (cursor == now)
            {
                cursor = follower.Join(now);
            }

            while (cursor < until)
            {
                var program = follower.Next(cursor);
                schedule.Programs.Add(program);
                cursor = program.EndUtc;
            }

            changed = true;
        }

        if (changed)
        {
            Trim(schedule, now);
            Save(channel.Id, schedule);
        }

        return schedule;
    }

    private List<PlannedItem> Planned(ChannelSchedule schedule, ChannelConfiguration channel, List<CatalogItem> catalog, DateTime now)
    {
        if (schedule.Plan is not { } plan)
        {
            return [];
        }

        if (!plan.Placed)
        {
            plan.Place(now, TimeZoneInfo.Local);
        }

        if (plan.Programs.TrueForAll(program => program.End <= now))
        {
            schedule.Plan = null;
            return [];
        }

        var planned = library.Resolve(plan, catalog);
        logger.LogInformation("Channel {Channel} follows shared programming: {Found} of {Total} programs are in the library", channel.Name, planned.Count, plan.Programs.Count);
        return planned;
    }

    /// <summary>Forgets old airings, except those of the current cycle: they are what must not repeat yet.</summary>
    private static void Trim(ChannelSchedule schedule, DateTime now)
    {
        // Read the cycle from what already aired: future programs may belong to a later one, and a rebuild drops them.
        var current = schedule.Programs.Where(program => program.StartUtc <= now)
            .GroupBy(GroupOf).ToDictionary(group => group.Key, group => group.Max(program => program.Cycle));
        var oldest = now - ProgramSelector.History;
        schedule.Programs.RemoveAll(program => program.EndUtc < oldest && program.Cycle < current.GetValueOrDefault(GroupOf(program)));

        static (ProgramKind, Guid) GroupOf(ScheduledProgram program) => ProgramSelector.GroupOf(program.Kind, program.SeriesId);
    }

    private static SelectorRules RulesOf(ChannelConfiguration channel) => new(
        new Quota(channel.SpecialsPerDay, channel.SpecialsPerWeek, channel.SpecialsPerSeriesPerDay, channel.SpecialsRestDays),
        new Quota(channel.MoviesPerDay, channel.MoviesPerWeek, channel.MoviesPerSeriesPerDay, channel.MoviesRestDays),
        channel.NoRepeatHours,
        channel.SeasonalPrograms,
        channel.AnnounceNext ? Card : TimeSpan.Zero);

    private static string Signature(SelectorRules rules, List<CatalogItem> catalog)
    {
        // The prefix changes with the way of mixing, so that an update also applies to what was already scheduled.
        var text = new StringBuilder("by series|").Append(rules);
        foreach (var item in catalog)
        {
            text.Append('|').Append(item.Id).Append(':').Append(item.Kind).Append(':').Append(item.Duration.Ticks).Append(':').Append(item.Holiday);
        }

        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text.ToString())));
    }

    private ChannelSchedule Load(Guid channelId)
    {
        if (_schedules.TryGetValue(channelId, out var schedule))
        {
            return schedule;
        }

        var file = FilePath(channelId);
        try
        {
            schedule = File.Exists(file) ? JsonSerializer.Deserialize<ChannelSchedule>(File.ReadAllText(file)) : null;
        }
        catch (JsonException error)
        {
            logger.LogError(error, "Schedule {File} is damaged; starting a new one", file);
        }

        return _schedules[channelId] = schedule ?? new ChannelSchedule();
    }

    private void Save(Guid channelId, ChannelSchedule schedule)
    {
        Directory.CreateDirectory(_folder);
        var file = FilePath(channelId);
        File.WriteAllText(file + ".tmp", JsonSerializer.Serialize(schedule));
        File.Move(file + ".tmp", file, overwrite: true);
    }

    private string FilePath(Guid channelId) => Path.Combine(_folder, channelId.ToString("N") + ".json");

    private sealed class ChannelSchedule
    {
        public string Signature { get; set; } = string.Empty;

        public SharedSchedule? Plan { get; set; }

        /// <summary>What the last signature was made from. Not stored.</summary>
        [JsonIgnore]
        public (List<CatalogItem> Catalog, SelectorRules Rules, string Signature)? Signed { get; set; }

        /// <summary>In air order.</summary>
        public List<ScheduledProgram> Programs { get; set; } = [];
    }
}
