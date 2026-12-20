using Jellyfin.Plugin.NostalgiaTV.Configuration;
using Jellyfin.Plugin.NostalgiaTV.Scheduling;
using MediaBrowser.Controller.Entities.TV;

namespace Jellyfin.Plugin.NostalgiaTV.Tests;

public class LibraryMatcherTests
{
    [Fact]
    public void Exporting_from_a_library_without_metadata_keeps_the_known_ids()
    {
        var source = new SeriesSource { Name = "Coraje, el Perro Cobarde", OriginalTitle = "Courage the Cowardly Dog", Year = 1999, Tvdb = "77435" };
        var item = new Series { Name = "coraje", ProviderIds = new() { ["Tmdb"] = "2085" } };

        LibraryMatcher.Identify(source, item);

        Assert.Equal("Coraje, el Perro Cobarde", source.Name);
        Assert.Equal("Courage the Cowardly Dog", source.OriginalTitle);
        Assert.Equal(1999, source.Year);
        Assert.Equal("77435", source.Tvdb);
        Assert.Equal("2085", source.Tmdb);
    }

    [Theory]
    [InlineData("Pokémon", null, 1997, "pokemon (1997)", null, 1997, true)]
    [InlineData("Ed, Edd y Eddy", "Ed, Edd n Eddy", 1999, "Ed Edd n Eddy", null, 1999, true)]
    [InlineData("Ben 10", null, 2005, "Ben 10", null, 2016, false)]
    [InlineData("Ben 10", null, 2005, "Ben 10", null, 2006, true)]
    [InlineData("Teen Titans", null, 2003, "Teen Titans Go!", null, 2003, false)]
    [InlineData("Teen Titans", null, null, "Teen Titans", null, 2003, true)]
    public void Titles_match_across_languages_and_spellings(
        string name, string? original, int? year, string otherName, string? otherOriginal, int? otherYear, bool expected) =>
        Assert.Equal(expected, LibraryMatcher.SameTitle(name, original, year, otherName, otherOriginal, otherYear));

    [Theory]
    [InlineData("Los Simpson", "The Simpsons", "Los Simpson: La película", "The Simpsons Movie", true)]
    [InlineData("Los Simpson", null, "Los Simpson: La película", null, true)]
    [InlineData("The Simpsons", null, "The Simpsons Movie", null, true)]
    [InlineData("Ed, Edd y Eddy", "Ed, Edd n Eddy", "El gran show", "Ed, Edd n Eddy's Big Picture Show", true)]
    [InlineData("Ben 10", null, "Ben 10: Secret of the Omnitrix", null, true)]
    [InlineData("Pokémon", null, "Pokemon - La película (1998)", null, true)]
    [InlineData("Friends", null, "Friends with Benefits", null, false)]
    [InlineData("Coraje", null, "Coraje", null, false)]
    [InlineData("Ben 10", null, "Ben 100", null, false)]
    public void Movies_are_linked_to_their_series(string series, string? seriesOriginal, string movie, string? movieOriginal, bool expected) =>
        Assert.Equal(expected, LibraryMatcher.IsMovieOf([series, seriesOriginal], [movie, movieOriginal]));
}
