namespace Jellyfin.Plugin.NostalgiaTV.Scheduling;

/// <summary>
/// Finds something to air in the slot of a program that cannot be played. The slot is filled exactly, so that
/// everything the guide announced after it stays on time.
/// </summary>
internal static class SlotFiller
{
    /// <summary>The last picture of a file is held this long at most; otherwise something else must follow.</summary>
    private static readonly TimeSpan LongestHold = TimeSpan.FromSeconds(20);

    /// <summary>What may be cut without missing more than the credits.</summary>
    private static readonly TimeSpan ShortestCut = TimeSpan.FromMinutes(2);

    /// <summary>So many missing files in a row mean that the whole disk is.</summary>
    private const int MaximumFailures = 10;

    /// <param name="nearby">Items that air around the slot: chosen only if there is nothing else.</param>
    /// <param name="canPlay">Slow, as it looks at the disk: asked only about the items chosen.</param>
    /// <returns>Consecutive programs from <paramref name="fromUtc"/> to <paramref name="toUtc"/>, or nothing.</returns>
    public static List<(CatalogItem Item, DateTime StartUtc, DateTime EndUtc)> Fill(
        IReadOnlyCollection<CatalogItem> catalog, IReadOnlySet<Guid> nearby, DateTime fromUtc, DateTime toUtc, Func<Guid, bool> canPlay, Random random)
    {
        var pool = catalog.Where(item => item.Kind == ProgramKind.Episode).ToList();
        if (pool.Count == 0)
        {
            pool = [.. catalog];
        }

        var programs = new List<(CatalogItem Item, DateTime StartUtc, DateTime EndUtc)>();
        var failures = 0;
        for (var cursor = fromUtc; cursor < toUtc;)
        {
            if (pool.Count == 0)
            {
                // A small channel has to repeat.
                pool = [.. programs.Select(program => program.Item).Distinct()];
                if (pool.Count == 0)
                {
                    return [];
                }
            }

            var left = toUtc - cursor;
            var item = Choose(pool, nearby, left, random);
            pool.Remove(item);
            if (!canPlay(item.Id))
            {
                if (++failures == MaximumFailures)
                {
                    return [];
                }

                continue;
            }

            var end = left - item.Duration <= LongestHold ? toUtc : cursor + item.Duration;
            programs.Add((item, cursor, end));
            cursor = end;
        }

        return programs;
    }

    private static CatalogItem Choose(List<CatalogItem> pool, IReadOnlySet<Guid> nearby, TimeSpan left, Random random)
    {
        var rested = pool.Where(item => !nearby.Contains(item.Id)).ToList();
        var items = rested.Count > 0 ? rested : pool;
        var shortest = items.Min(item => item.Duration);

        // Best, one that ends with the slot; then, one that leaves room for another; then, the one that is cut the least.
        var candidates = items.Where(item => item.Duration >= left - LongestHold && item.Duration <= left + ShortestCut).ToList();
        if (candidates.Count == 0)
        {
            candidates = items.Where(item => item.Duration <= left - shortest).ToList();
        }

        if (candidates.Count == 0)
        {
            candidates = [items.Where(item => item.Duration >= left).MinBy(item => item.Duration) ?? items.MaxBy(item => item.Duration)!];
        }

        // A series first, as everywhere: its number of episodes gives no advantage.
        var series = candidates.GroupBy(item => item.SeriesId).ToList();
        var episodes = series[random.Next(series.Count)].ToList();
        return episodes[random.Next(episodes.Count)];
    }
}
