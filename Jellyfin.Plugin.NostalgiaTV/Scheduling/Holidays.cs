using System.Text.RegularExpressions;

namespace Jellyfin.Plugin.NostalgiaTV.Scheduling;

public enum Holiday
{
    None,
    Halloween,
    Christmas
}

/// <summary>October is Halloween and December is Christmas, in the server's local time.</summary>
public static partial class Holidays
{
    public static Holiday At(DateTime local) => local.Month switch
    {
        10 => Holiday.Halloween,
        12 => Holiday.Christmas,
        _ => Holiday.None
    };

    /// <summary>The holiday a program is about, according to its titles and tags.</summary>
    public static Holiday Of(IEnumerable<string?> texts)
    {
        var text = string.Join('\n', texts);
        return HalloweenWords().IsMatch(text) ? Holiday.Halloween
            : ChristmasWords().IsMatch(text) ? Holiday.Christmas
            : Holiday.None;
    }

    [GeneratedRegex(@"\b(halloween|noche de brujas|d[ií]a de (los )?muertos|treehouse of horror|casa ?(del [aá]rbol)? del (horror|terror)|casita del (horror|terror))\b", RegexOptions.IgnoreCase)]
    private static partial Regex HalloweenWords();

    [GeneratedRegex(@"\b(christmas|xmas|navidad|navide[nñ][oa]s?|nochebuena|santa claus|pap[aá] noel)\b", RegexOptions.IgnoreCase)]
    private static partial Regex ChristmasWords();
}
