using Jellyfin.Plugin.NostalgiaTV.Scheduling;

namespace Jellyfin.Plugin.NostalgiaTV.LiveTv;

/// <summary>What an app reports every few seconds while it plays a channel.</summary>
/// <param name="PlayId">Changes when the app tunes in again.</param>
internal sealed record WatchReport(string SessionId, string? PlayId, Guid ChannelId, IReadOnlyList<Guid> UserIds, bool Paused, bool Ended, DateTime Utc);

/// <summary>
/// Adds up how long each user has watched each program. The clock and the schedule tell which one it is: for the
/// app, a channel is a single endless video.
/// </summary>
/// <param name="programAt">What a channel aired at a moment.</param>
/// <param name="lengthOf">How long the whole file lasts, also if the channel aired only a part.</param>
internal sealed class WatchLedger(Func<Guid, DateTime, ScheduledProgram?> programAt, Func<Guid, TimeSpan?> lengthOf)
{
    /// <summary>Leaves room for tuning in late and for skipping the credits.</summary>
    private const double Enough = 0.8;

    /// <summary>Apps report every few seconds; after a longer silence nobody knows what happened.</summary>
    private static readonly TimeSpan MaximumSilence = TimeSpan.FromMinutes(2);

    private readonly Lock _lock = new();
    private readonly Dictionary<string, Viewer> _viewers = [];
    private readonly Dictionary<(Guid UserId, Guid ItemId, DateTime StartUtc), Airing> _airings = [];

    /// <returns>Who has just seen enough of what. Each airing is told only once.</returns>
    public List<(Guid UserId, Guid ItemId)> Add(WatchReport report)
    {
        lock (_lock)
        {
            List<(Guid, Guid)> seen = [];
            var behind = TimeSpan.Zero;
            if (_viewers.TryGetValue(report.SessionId, out var viewer) && viewer.ChannelId == report.ChannelId && viewer.PlayId == report.PlayId)
            {
                var elapsed = report.Utc - viewer.Utc;
                behind = viewer.Behind;
                if (viewer.Paused)
                {
                    // Whoever pauses continues where they were, so from then on they are behind the schedule.
                    behind += elapsed;
                }
                else if (elapsed > TimeSpan.Zero && elapsed <= MaximumSilence && programAt(report.ChannelId, viewer.Utc - behind) is { } program)
                {
                    seen.AddRange(report.UserIds.Where(userId => Watch(userId, program, elapsed)).Select(userId => (userId, program.ItemId)));
                }
            }

            if (report.Ended)
            {
                _viewers.Remove(report.SessionId);
            }
            else
            {
                _viewers[report.SessionId] = new Viewer(report.ChannelId, report.PlayId, behind, report.Paused, report.Utc);
            }

            return seen;
        }
    }

    /// <summary>The session plays something else.</summary>
    public void Forget(string sessionId)
    {
        lock (_lock)
        {
            _viewers.Remove(sessionId);
        }
    }

    private bool Watch(Guid userId, ScheduledProgram program, TimeSpan elapsed)
    {
        var key = (userId, program.ItemId, program.StartUtc);
        if (!_airings.TryGetValue(key, out var airing))
        {
            foreach (var old in _airings.Keys.Where(other => other.StartUtc < program.StartUtc.AddDays(-2)).ToList())
            {
                _airings.Remove(old);
            }

            _airings[key] = airing = new Airing();
        }

        airing.Watched += elapsed;
        if (airing.Told || lengthOf(program.ItemId) is not { } length || airing.Watched < length * Enough)
        {
            return false;
        }

        return airing.Told = true;
    }

    private sealed record Viewer(Guid ChannelId, string? PlayId, TimeSpan Behind, bool Paused, DateTime Utc);

    private sealed class Airing
    {
        public TimeSpan Watched { get; set; }

        public bool Told { get; set; }
    }
}
