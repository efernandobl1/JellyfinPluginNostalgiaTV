using Jellyfin.Plugin.NostalgiaTV.Scheduling;

namespace Jellyfin.Plugin.NostalgiaTV.Tests;

public class SlotFillerTests
{
    private static readonly DateTime Start = new(2026, 1, 5, 20, 0, 0, DateTimeKind.Utc);

    [Theory]
    [InlineData(5)]
    [InlineData(22)]
    [InlineData(37)]
    [InlineData(121)]
    public void Any_slot_is_filled_without_gaps_or_fragments(int minutes)
    {
        for (var seed = 0; seed < 50; seed++)
        {
            var programs = Fill(Episodes(40), minutes, seed: seed);

            Assert.Equal(Start, programs[0].StartUtc);
            Assert.Equal(Start.AddMinutes(minutes), programs[^1].EndUtc);
            Assert.All(programs.Zip(programs.Skip(1)), pair => Assert.Equal(pair.First.EndUtc, pair.Second.StartUtc));
            Assert.All(programs, program => Assert.True(program.EndUtc - program.StartUtc >= TimeSpan.FromMinutes(5)));
            Assert.All(programs, program => Assert.True(program.EndUtc - program.StartUtc <= program.Item.Duration + TimeSpan.FromSeconds(20)));
            Assert.Equal(programs.Count, programs.Select(program => program.Item.Id).Distinct().Count());
        }
    }

    [Fact]
    public void An_episode_gives_way_to_one_as_long()
    {
        var program = Assert.Single(Fill(Episodes(40), 22));

        Assert.InRange(program.Item.Duration, TimeSpan.FromMinutes(21.6), TimeSpan.FromMinutes(24));
    }

    [Fact]
    public void A_small_channel_repeats_rather_than_leaving_a_gap()
    {
        var programs = Fill(Episodes(2), 121);

        Assert.Equal(Start.AddMinutes(121), programs[^1].EndUtc);
    }

    [Fact]
    public void Missing_files_and_what_airs_nearby_are_avoided()
    {
        var catalog = Episodes(40);
        var missing = catalog.Take(5).Select(item => item.Id).ToHashSet();
        var nearby = catalog.Skip(5).Take(20).Select(item => item.Id).ToHashSet();

        var programs = Fill(catalog, 121, nearby, id => !missing.Contains(id));

        Assert.All(programs, program => Assert.DoesNotContain(program.Item.Id, missing.Union(nearby)));
    }

    private static List<CatalogItem> Episodes(int count) =>
        [.. Enumerable.Range(0, count).Select(index => new CatalogItem(Guid.NewGuid(), Guid.NewGuid(), ProgramKind.Episode, TimeSpan.FromSeconds((21 * 60) + (index % 4 * 30))))];

    private static List<(CatalogItem Item, DateTime StartUtc, DateTime EndUtc)> Fill(
        List<CatalogItem> catalog, int minutes, HashSet<Guid>? nearby = null, Func<Guid, bool>? canPlay = null, int seed = 1) =>
        SlotFiller.Fill(catalog, nearby ?? [], Start, Start.AddMinutes(minutes), canPlay ?? (_ => true), new Random(seed));
}
