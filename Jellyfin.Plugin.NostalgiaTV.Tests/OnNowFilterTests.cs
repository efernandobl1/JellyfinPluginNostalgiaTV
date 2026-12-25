using Jellyfin.Plugin.NostalgiaTV.Api;
using MediaBrowser.Model.Dto;
using MediaBrowser.Model.Entities;

namespace Jellyfin.Plugin.NostalgiaTV.Tests;

public class OnNowFilterTests
{
    [Fact]
    public void The_channel_replaces_the_program_and_its_picture()
    {
        var program = Program();

        OnNowFilter.ShowChannel(program, "Cartoon Network City", "ntvTag", 2);

        Assert.Equal("Cartoon Network City", program.Name);
        Assert.Equal("Bob Esponja - Pantalones rotos", program.EpisodeTitle);
        Assert.Null(program.IndexNumber);
        Assert.Equal("ntvTag", Assert.Single(program.ImageTags).Value);
        Assert.Equal(2, program.PrimaryImageAspectRatio);
    }

    [Fact]
    public void Without_a_logo_the_picture_of_the_program_stays()
    {
        var film = Program();
        film.EpisodeTitle = null;

        OnNowFilter.ShowChannel(film, "Cine", null, null);

        Assert.Equal("Bob Esponja", film.EpisodeTitle);
        Assert.Equal("old", film.ImageTags[ImageType.Primary]);
    }

    [Fact]
    public void Only_our_image_tags_name_a_channel()
    {
        var id = Guid.NewGuid();

        Assert.Equal(id, OnNowFilter.ChannelIn(OnNowFilter.TagFor(id, "abc")));
        Assert.Null(OnNowFilter.ChannelIn("a6b84526e2160b3b39f20e33fe49944c"));
        Assert.Null(OnNowFilter.ChannelIn("ntv"));
        Assert.Null(OnNowFilter.ChannelIn(null));
    }

    private static BaseItemDto Program() => new()
    {
        Name = "Bob Esponja",
        EpisodeTitle = "Pantalones rotos",
        IndexNumber = 4,
        ParentIndexNumber = 1,
        ImageTags = new Dictionary<ImageType, string> { [ImageType.Primary] = "old" }
    };
}
