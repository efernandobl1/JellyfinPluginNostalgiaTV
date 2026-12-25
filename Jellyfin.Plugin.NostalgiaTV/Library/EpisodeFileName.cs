using System.Globalization;
using System.Text.RegularExpressions;
using MediaBrowser.Controller.Entities.TV;

namespace Jellyfin.Plugin.NostalgiaTV.Library;

/// <summary>
/// What a file name tells about an episode made of several stories: all of them in one file, "S01E02 Bubblestand _
/// Ripped Pants", or one per file, "S01E02A" and "S01E02B".
/// </summary>
/// <param name="Part">The letter, in upper case; null if the file is the whole episode.</param>
/// <param name="Titles">Empty if the name has none.</param>
internal sealed partial record EpisodeFileName(int Number, char? Part, IReadOnlyList<string> Titles)
{
    private const int MaximumTitles = 4;

    public static EpisodeFileName? Of(Episode episode) => Parse(Path.GetFileNameWithoutExtension(episode.Path), episode.SeriesName);

    /// <returns>Null if the name has no recognizable episode number.</returns>
    public static EpisodeFileName? Parse(string name, string? seriesName = null)
    {
        var marker = new[] { SeasonAndEpisode(), Cross(), LeadingNumber(), NumberAndLetter() }.Select(pattern => pattern.Match(name)).FirstOrDefault(match => match.Success);
        if (marker is null)
        {
            return null;
        }

        var letter = marker.Groups["part"];
        return new EpisodeFileName(
            int.Parse(marker.Groups["number"].Value, CultureInfo.InvariantCulture),
            letter.Success ? char.ToUpperInvariant(letter.Value[0]) : null,
            TitlesIn(name[(marker.Index + marker.Length)..], seriesName));
    }

    /// <summary>In "05 Horror En 2-d" Jellyfin may take the 2 for the episode.</summary>
    public bool IsMisread(int number) => number != Number
        && Titles.Any(title => Digits().Matches(title).Any(match => int.TryParse(match.Value, out var other) && other == number));

    /// <summary>The title the episode should have, given the current one. Asking again with the answer does not change it.</summary>
    public string Improve(string current, string fileName)
    {
        // Without anything better, Jellyfin uses the name of the file.
        string[] official = current == fileName || SeasonNumbering.IsGeneric(current) ? [] : EpisodeAlignment.StoriesIn(current);
        if (Part is not { } part)
        {
            return Titles.Count > official.Length ? string.Join(" / ", Titles) : current;
        }

        var mark = $" ({part})";
        if (current.EndsWith(mark, StringComparison.Ordinal))
        {
            return current;
        }

        // The official title is preferred, because it comes in the language of the library.
        var title = official.Length > 1 ? official.ElementAtOrDefault(part - 'A') : null;
        return (title ?? (Titles.Count > 0 ? string.Join(" / ", Titles) : official.Length > 0 ? current : $"Episodio {Number}")) + mark;
    }

    private static List<string> TitlesIn(string text, string? seriesName)
    {
        if (!text.Contains(' '))
        {
            // "Culture.Shock._.F.U.N..1080p": the dots are spaces, except in initials.
            text = Initials().Replace(text, match => match.Value.Replace('.', '\u0001') + ".");
            text = text.Contains('.') ? text.Replace('.', ' ') : text.Replace('_', ' ');
            text = text.Replace('\u0001', '.');
        }

        text = Bracketed().Replace(text, " ");
        if (ReleaseTag().Match(text) is { Success: true } tag)
        {
            text = text[..tag.Index];
        }

        var titles = Separator().Split(text.TrimStart(' ', '-', '_', '.', '–', ','))
            .Select(title => Spaces().Replace(title, " ").Trim(' ', '-', '_', '–', ','))
            .Where(title => title.Any(char.IsLetter) && !title.Equals(seriesName, StringComparison.OrdinalIgnoreCase)).ToList();

        // "Title - Part 2" is one title, and with too many pieces they are something else.
        return titles.Count > MaximumTitles ? [] : titles.Skip(1).Any(title => PartOfTitle().IsMatch(title)) ? [string.Join(" - ", titles)] : titles;
    }

    [GeneratedRegex(@"[Ss]\d{1,4}[ ._-]*[Ee](?<number>\d{1,4})(-?[Ee]?\d+)*(?<part>[a-dA-D])?(?![\p{L}\d])")]
    private static partial Regex SeasonAndEpisode();

    [GeneratedRegex(@"(?<![\p{L}\d])\d{1,2}[xX](?<number>\d{1,3})(?<part>[a-dA-D])?(?![\p{L}\d])")]
    private static partial Regex Cross();

    [GeneratedRegex(@"^\s*(?<number>\d{1,3})(-\d{1,3}(?!\d))*(?<part>[a-dA-D])?(?=[ ._-]|$)")]
    private static partial Regex LeadingNumber();

    [GeneratedRegex(@"\d+")]
    private static partial Regex Digits();

    [GeneratedRegex(@"[ ._-](?<number>\d{1,3})(?<part>[a-dA-D])(?=[ ._-]|$)")]
    private static partial Regex NumberAndLetter();

    [GeneratedRegex(@"(?<=^|[ ._])(?:\p{Lu}\.){2,}")]
    private static partial Regex Initials();

    [GeneratedRegex(@"\[[^\]]*\]|\{[^}]*\}")]
    private static partial Regex Bracketed();

    [GeneratedRegex(@"(?<![\p{L}\d])(\d{3,4}[pi]|\d{3,4}x\d{3,4}|WEB[ ._-]?(DL|Rip)|WEB|HDTV|HDRip|DVD[ ._-]?Rip|BluRay|Blu-Ray|BD[ ._-]?Rip|BRRip|REMUX|[xh][ .]?26[45]|HEVC|XviD|Dual|Latino|Castellano)(?![\p{L}\d])", RegexOptions.IgnoreCase)]
    private static partial Regex ReleaseTag();

    /// <summary>A comma counts only with a space before it, as nobody writes it inside a title.</summary>
    [GeneratedRegex(@"\s+[-–—_/+,]\s+|\s*;\s+")]
    private static partial Regex Separator();

    [GeneratedRegex(@"^(parte|part|pt)\b", RegexOptions.IgnoreCase)]
    private static partial Regex PartOfTitle();

    [GeneratedRegex(@"\s+")]
    private static partial Regex Spaces();
}
