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
    /// <returns>
    /// One range per file, or null if the titles do not tell enough. Files that belong somewhere else, like a special
    /// among the episodes, go after the last one: there they do not get the data of another episode.
    /// </returns>
    public static EpisodeRange[]? Align(IReadOnlyList<EpisodeFileName> files, IReadOnlyList<IReadOnlyList<string>> catalog)
    {
        if (!files.Any(file => file.Part is not null || file.Titles.Count > 1))
        {
            return null;
        }

        var titles = new CatalogTitles(catalog);
        var ranges = files.Select(file => RangeOf(file, titles, catalog)).ToArray();
        Settle(ranges, files, titles);
        if (Overlaps(ranges))
        {
            return null;
        }

        var byTitle = ranges.Count(range => range is not null);
        var countsStories = ranges.Any(range => range?.Last > range?.First);
        FillGaps(ranges, files, catalog.Count);
        var order = InOrder(files).Where(index => ranges[index] is null).ToArray();
        if (order.Length > 0 && (!countsStories || byTitle * 2 < files.Count))
        {
            return null;
        }

        for (var position = 0; position < order.Length; position++)
        {
            var number = catalog.Count + position + 1;
            ranges[order[position]] = new EpisodeRange(number, number);
        }

        return ranges.Select(range => range!.Value).ToArray();
    }

    public static string[] StoriesIn(string title) => title.Split('/', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    private static int LengthOf(EpisodeFileName file) => file.Part is null ? Math.Max(1, file.Titles.Count) : 1;

    private static IEnumerable<int> InOrder(IReadOnlyList<EpisodeFileName> files) =>
        Enumerable.Range(0, files.Count).OrderBy(index => files[index].Number).ThenBy(index => files[index].Part);

    private static bool Overlaps(EpisodeRange?[] ranges)
    {
        var sorted = ranges.OfType<EpisodeRange>().OrderBy(range => range.First).ToArray();
        return sorted.Zip(sorted.Skip(1)).Any(pair => pair.Second.First <= pair.First.Last);
    }

    /// <summary>A file may join stories that are apart online: if another file has the place next to it, only the title found counts.</summary>
    private static void Settle(EpisodeRange?[] ranges, IReadOnlyList<EpisodeFileName> files, CatalogTitles titles)
    {
        var original = ranges.ToArray();
        for (var index = 0; index < ranges.Length; index++)
        {
            if (original[index] is { } range
                && files[index].Titles.Select(titles.NumberOf).OfType<int>().Distinct().ToArray() is [var only] && range.Last > range.First
                && original.Where((other, position) => position != index && other?.First <= range.Last && other?.Last >= range.First).Any())
            {
                ranges[index] = new EpisodeRange(only, only);
            }
        }
    }

    /// <summary>Files without a known title take the place between their neighbors, if they fill it exactly.</summary>
    private static void FillGaps(EpisodeRange?[] ranges, IReadOnlyList<EpisodeFileName> files, int count)
    {
        var order = InOrder(files).ToArray();
        var known = order.Select(index => ranges[index]?.First).OfType<int>().ToArray();
        if (!known.SequenceEqual(known.Order()))
        {
            return; // In another order than online, neighbors do not tell anything.
        }

        for (var from = 0; from < order.Length; from++)
        {
            var to = from;
            while (to < order.Length && ranges[order[to]] is null)
            {
                to++;
            }

            if (to == from)
            {
                continue;
            }

            var next = from == 0 ? 1 : ranges[order[from - 1]]!.Value.Last + 1;
            var end = to == order.Length ? count : ranges[order[to]]!.Value.First - 1;
            var isFree = !ranges.Any(range => range?.First <= end && range?.Last >= next);
            if (isFree && order[from..to].Sum(index => LengthOf(files[index])) == end - next + 1)
            {
                foreach (var index in order[from..to])
                {
                    var last = next + LengthOf(files[index]) - 1;
                    ranges[index] = new EpisodeRange(next, last);
                    next = last + 1;
                }
            }

            from = to;
        }
    }

    private static EpisodeRange? RangeOf(EpisodeFileName file, CatalogTitles titles, IReadOnlyList<IReadOnlyList<string>> catalog)
    {
        var found = file.Titles.Select((title, position) => (Position: position, Number: titles.NumberOf(title) ?? 0))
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

    /// <summary>Finds an episode by its title, allowing for the typos of file names. Titles that several episodes share do not tell anything.</summary>
    private sealed class CatalogTitles(IReadOnlyList<IReadOnlyList<string>> catalog)
    {
        private const int ShortestWithTypos = 8;
        private const int LettersPerTypo = 8;

        private readonly Dictionary<string, int> _numbers = catalog
            .SelectMany((titles, index) => titles.SelectMany(StoriesIn).Select(LibraryMatcher.Normalize).Distinct().Select(title => (Title: title, Number: index + 1)))
            .Where(entry => entry.Title.Length > 0).GroupBy(entry => entry.Title).Where(group => group.Count() == 1)
            .ToDictionary(group => group.Key, group => group.First().Number);

        public int? NumberOf(string title)
        {
            var key = LibraryMatcher.Normalize(title);
            if (_numbers.TryGetValue(key, out var number))
            {
                return number;
            }

            var similar = key.Length < ShortestWithTypos ? [] : _numbers
                .Where(entry => Ordinal(entry.Key) == Ordinal(key) && Distance(entry.Key, key) <= key.Length / LettersPerTypo)
                .Select(entry => entry.Value).Distinct().ToArray();
            return similar is [var only] ? only : null;
        }

        /// <summary>"Part 1" and "Part 2", or "II" and "III", are never a typo.</summary>
        private static string Ordinal(string key) => string.Concat(key.Where(char.IsDigit)) + key[key.TrimEnd('I').Length..];

        private static int Distance(string first, string second)
        {
            var row = Enumerable.Range(0, second.Length + 1).ToArray();
            for (var i = 1; i <= first.Length; i++)
            {
                var diagonal = row[0];
                row[0] = i;
                for (var j = 1; j <= second.Length; j++)
                {
                    var above = row[j];
                    row[j] = Math.Min(Math.Min(above, row[j - 1]) + 1, diagonal + (first[i - 1] == second[j - 1] ? 0 : 1));
                    diagonal = above;
                }
            }

            return row[^1];
        }
    }
}
