namespace Jellyfin.Plugin.NostalgiaTV.Scheduling;

public sealed record PlannedItem(CatalogItem Item, DateTime StartUtc, DateTime EndUtc, bool Cut = false);

/// <summary>Airs planned programs at their time and lets the selector fill whatever the plan leaves empty.</summary>
public sealed class PlanFollower
{
    /// <summary>Copies of an episode differ by some seconds: a shorter gap is not worth another program.</summary>
    private static readonly TimeSpan SmallGap = TimeSpan.FromMinutes(5);

    private readonly ProgramSelector _selector;
    private readonly List<PlannedItem> _pending;
    private readonly HashSet<Guid> _reserved;

    /// <param name="planned">In air order.</param>
    public PlanFollower(ProgramSelector selector, IEnumerable<PlannedItem> planned)
    {
        _selector = selector;
        _pending = [.. planned];
        _reserved = [.. _pending.Select(entry => entry.Item.Id)];
    }

    /// <summary>When a channel starts, the program planned for this moment is already under way.</summary>
    public DateTime Join(DateTime nowUtc) =>
        _pending.FindLast(entry => entry.StartUtc <= nowUtc && entry.EndUtc > nowUtc)?.StartUtc ?? nowUtc;

    public ScheduledProgram Next(DateTime startUtc)
    {
        // One that would start past its middle is skipped, so delays never pile up.
        while (_pending.Count > 0 && startUtc > _pending[0].StartUtc + ((_pending[0].EndUtc - _pending[0].StartUtc) / 2))
        {
            _pending.RemoveAt(0);
        }

        if (_pending.Count == 0)
        {
            return _selector.Next(startUtc);
        }

        // If nothing fits in the gap, starting a little early beats starting very late.
        var next = _pending[0];
        var gap = next.StartUtc - startUtc;
        if (gap > SmallGap && gap > _selector.ShortestDuration / 2)
        {
            return _selector.Next(startUtc, _reserved, gap + SmallGap);
        }

        _pending.RemoveAt(0);

        // The plan may come from a channel without announcements: a week of them would delay it by an hour.
        return _selector.Air(next.Item, startUtc, next.Cut && next.EndUtc > startUtc ? next.EndUtc : null, next.EndUtc);
    }
}
