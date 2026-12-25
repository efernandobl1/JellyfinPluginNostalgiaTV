using Jellyfin.Plugin.NostalgiaTV.Scheduling;

namespace Jellyfin.Plugin.NostalgiaTV.Library;

/// <summary>The episodes of an online database that a file contains.</summary>
internal readonly record struct EpisodeRange(int First, int Last);

/// <summary>
/// Databases often number every story, while a file has two or three: the second file is not episode 2, but 4 and 5.
/// Finds the right numbers of a whole season by its titles.
/// </summary>
internal static class EpisodeAlignment
{
    /// <param name="files">The files of a season, whichever are there.</param>
    /// <param name="catalog">Known titles of each episode, from the first one on, in any language.</param>
    /// <returns>One range per file, or null if the season cannot be placed completely: half of it would be worse than nothing.</returns>
    public static EpisodeRange[]? Align(IReadOnlyList<EpisodeFileName> files, IReadOnlyList<IReadOnlyList<string>> catalog)
    {
        if (!files.Any(file => file.Part is not null || file.Titles.Count > 1))
        {
            return null;
        }

        var numbers = NumbersByTitle(catalog);
        var ranges = files.Select(file => RangeOf(file, numbers, catalog)).ToArray();
        var order = Enumerable.Range(0, files.Count).OrderBy(index => files[index].Number).ThenBy(index => files[index].Part).ToArray();
        for (var from = 0; from < order.Length; from++)
        {
            if (ranges[order[from]] is not null)
            {
                continue;
            }

            // Files without a known title take the place between their neighbors, if they fill it exactly.
            var to = from;
            while (to < order.Length && ranges[order[to]] is null)
            {
                to++;
            }

            var next = from == 0 ? 1 : ranges[order[from - 1]]!.Value.Last + 1;
            var end = to == order.Length ? catalog.Count : ranges[order[to]]!.Value.First - 1;
            if (order[from..to].Sum(index => LengthOf(files[index])) != end - next + 1)
            {
                return null;
            }

            foreach (var index in order[from..to])
            {
                ranges[index] = new EpisodeRange(next, next += LengthOf(files[index]) - 1);
                next++;
            }
        }

        var placed = ranges.Select(range => range!.Value).ToArray();
        var sorted = placed.OrderBy(range => range.First).ToArray();
        return sorted.Zip(sorted.Skip(1)).Any(pair => pair.Second.First <= pair.First.Last) ? null : placed;
    }

    public static string[] StoriesIn(string title) => title.Split('/', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    private static int LengthOf(EpisodeFileName file) => file.Part is null ? Math.Max(1, file.Titles.Count) : 1;

    /// <summary>Titles that several episodes share do not tell anything.</summary>
    private static Dictionary<string, int> NumbersByTitle(IReadOnlyList<IReadOnlyList<string>> catalog) =>
        catalog.SelectMany((titles, index) => titles.SelectMany(StoriesIn).Select(LibraryMatcher.Normalize).Distinct().Select(title => (Title: title, Number: index + 1)))
            .Where(entry => entry.Title.Length > 0).GroupBy(entry => entry.Title).Where(group => group.Count() == 1)
            .ToDictionary(group => group.Key, group => group.First().Number);

    private static EpisodeRange? RangeOf(EpisodeFileName file, Dictionary<string, int> numbers, IReadOnlyList<IReadOnlyList<string>> catalog)
    {
        var found = file.Titles.Select((title, position) => (Position: position, Number: numbers.GetValueOrDefault(LibraryMatcher.Normalize(title))))
            .Where(entry => entry.Number > 0).ToList();
        if (found.Count == 0)
        {
            return null;
        }

        var (first, last) = (found.Min(entry => entry.Number), found.Max(entry => entry.Number));
        if (first == last && (LengthOf(file) == 1 || catalog[first - 1].Any(title => StoriesIn(title).Length > 1)))
        {
            return new EpisodeRange(first, last);
        }

        if (found.Count < file.Titles.Count)
        {
            // The titles found tell where the others are, unless they disagree.
            first = found[0].Number - found[0].Position;
            last = first + file.Titles.Count - 1;
            if (first < 1 || last > catalog.Count || found.Exists(entry => entry.Number - entry.Position != first))
            {
                return null;
            }
        }

        return last - first + 1 == file.Titles.Count ? new EpisodeRange(first, last) : null;
    }
}
