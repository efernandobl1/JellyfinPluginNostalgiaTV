namespace Jellyfin.Plugin.NostalgiaTV.Scheduling;

/// <summary>A day of episodes of one series, mixed and without repeating any.</summary>
public static class SeriesQueue
{
    /// <summary>The web client asks for the whole queue in one address, and the server takes up to 8 KB.</summary>
    public const int MaximumEpisodes = 200;

    private static readonly TimeSpan Length = TimeSpan.FromDays(1);

    /// <returns>Less than a day if the series is shorter.</returns>
    public static List<CatalogItem> Create(IEnumerable<CatalogItem> episodes, Random random)
    {
        var mixed = episodes.ToArray();
        random.Shuffle(mixed);
        var total = TimeSpan.Zero;
        var queue = new List<CatalogItem>();
        foreach (var episode in mixed.Take(MaximumEpisodes).TakeWhile(_ => total < Length))
        {
            queue.Add(episode);
            total += episode.Duration;
        }

        return queue;
    }
}
