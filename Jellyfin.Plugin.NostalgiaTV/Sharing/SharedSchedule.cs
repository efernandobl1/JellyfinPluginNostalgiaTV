using Jellyfin.Plugin.NostalgiaTV.Configuration;
using Jellyfin.Plugin.NostalgiaTV.Scheduling;

namespace Jellyfin.Plugin.NostalgiaTV.Sharing;

/// <summary>
/// A program described without library ids. Times are wall clock, so that a morning show stays a morning
/// show in another time zone.
/// </summary>
/// <param name="Source">Position in the channel's series, or in its movies.</param>
/// <param name="Cut">It must stop at <paramref name="End"/>, even if the file is longer.</param>
public sealed record SharedProgram(DateTime Start, DateTime End, ProgramKind Kind, int Source, int? Season, int? Episode, bool Cut = false);

/// <summary>
/// A week of programming that came with an imported channel. It is kept until it has aired: episodes added
/// to the library in the meantime take the slot that was planned for them.
/// </summary>
public sealed class SharedSchedule
{
    public static readonly TimeSpan Length = TimeSpan.FromDays(7);

    public List<SeriesSource> Series { get; set; } = [];

    public List<MovieSource> Movies { get; set; } = [];

    /// <summary>In wall clock time until <see cref="Placed"/>, in UTC afterwards.</summary>
    public List<SharedProgram> Programs { get; set; } = [];

    public bool Placed { get; set; }

    /// <summary>Moves every program by whole weeks to its next occurrence: same weekday, same hour.</summary>
    public void Place(DateTime nowUtc, TimeZoneInfo timeZone)
    {
        var now = TimeZoneInfo.ConvertTimeFromUtc(nowUtc, timeZone);
        Programs = [.. Programs.Select(program =>
        {
            var weeks = Math.Floor((now - program.End) / Length) + 1;
            var shift = Length * weeks;
            return program with { Start = ToUtc(program.Start + shift, timeZone), End = ToUtc(program.End + shift, timeZone) };
        }).OrderBy(program => program.Start)];

        // The week rarely ends exactly between two programs. Cutting the one at the seam keeps all the others on time.
        for (var index = 0; index < Programs.Count - 1; index++)
        {
            if (Programs[index].End > Programs[index + 1].Start)
            {
                Programs[index] = Programs[index] with { End = Programs[index + 1].Start, Cut = true };
            }
        }

        Programs.RemoveAll(program => program.End <= program.Start);
        Placed = true;
    }

    private static DateTime ToUtc(DateTime local, TimeZoneInfo timeZone)
    {
        // The hour skipped when daylight saving time starts does not exist.
        var valid = timeZone.IsInvalidTime(local) ? local.AddHours(1) : local;
        return TimeZoneInfo.ConvertTimeToUtc(DateTime.SpecifyKind(valid, DateTimeKind.Unspecified), timeZone);
    }
}
