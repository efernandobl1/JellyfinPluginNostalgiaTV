using Jellyfin.Plugin.NostalgiaTV.Streaming;
using MediaBrowser.Model.Entities;

namespace Jellyfin.Plugin.NostalgiaTV.Tests;

public class StreamingTests
{
    [Fact]
    public void Continuity_counters_continue_across_processes()
    {
        var rewriter = new TsPacketRewriter();
        var first = Packets(0, 1, 2);
        var second = Packets(0, 1);

        rewriter.Rewrite(first);
        rewriter.Rewrite(second);

        Assert.Equal([0, 1, 2], Counters(first));
        Assert.Equal([3, 4], Counters(second));
    }

    [Fact]
    public void The_clock_is_read_from_the_adaptation_field()
    {
        var packet = new byte[188];
        long ticks = 90000L * 3600;
        packet[0] = 0x47;
        packet[3] = 0x20;
        packet[4] = 183;
        packet[5] = 0x10;
        packet[6] = (byte)(ticks >> 25);
        packet[7] = (byte)(ticks >> 17);
        packet[8] = (byte)(ticks >> 9);
        packet[9] = (byte)(ticks >> 1);
        packet[10] = (byte)((ticks & 1) << 7);

        Assert.Equal(TimeSpan.FromHours(1), new TsPacketRewriter().Rewrite(packet));
    }

    [Fact]
    public void Viewers_read_independently()
    {
        var buffer = new BroadcastBuffer(TimeSpan.FromSeconds(10));
        buffer.Append([1, 2, 3]);
        using var first = buffer.OpenReader();
        using var second = buffer.OpenReader();
        var data = new byte[2];

        Assert.Equal(2, first.Read(data));
        Assert.Equal(1, first.Read(data));
        Assert.Equal(3, data[0]);
        Assert.Equal(0, first.Read(data));
        Assert.Equal(2, second.Read(data));
        Assert.Equal([1, 2], data);
    }

    [Theory]
    [InlineData("latino, spa", 2)]
    [InlineData("spa", 1)]
    [InlineData("jpn", 0)]
    [InlineData("", 0)]
    public void Audio_follows_the_preference_order(string preference, int expected)
    {
        List<MediaStream> tracks =
        [
            new() { Language = "eng", IsDefault = true },
            new() { Language = "spa", Title = "Castellano" },
            new() { Language = "spa", Title = "Español Latino" }
        ];

        Assert.Equal(expected, AudioTrackPicker.Pick(tracks, preference));
    }

    [Fact]
    public void The_crt_mask_darkens_lines_and_corners_but_not_the_center()
    {
        var look = new CrtLook(Curvature: true, Vignette: true, Intensity: 20, Density: 2);

        Assert.Equal(0.2, CrtMask.Darkness(look, 640, 360, 1280, 720), 2);
        Assert.Equal(0, CrtMask.Darkness(look, 640, 362, 1280, 720), 2);
        Assert.True(CrtMask.Darkness(look, 0, 1, 1280, 720) > 0.8);
        Assert.Equal(0, CrtMask.Darkness(new CrtLook(false, false, 0, 2), 0, 0, 1280, 720));
    }

    [Fact]
    public void Lines_fall_on_whole_rows_of_a_television()
    {
        int[] heights = [480, 720, 1080];
        Assert.All(heights, height => Assert.All(Enumerable.Range(1, CrtLook.MaxDensity), density => Assert.Equal(0, CrtMask.Period(density, height) * 1080 % height)));
        Assert.Equal([2, 4, 6, 8, 10], Enumerable.Range(1, 5).Select(density => CrtMask.Period(density, 720)));
        Assert.Equal([2, 6, 9, 12, 15], Enumerable.Range(1, 5).Select(density => CrtMask.Period(density, 1080)));
    }

    [Fact]
    public void The_banner_is_a_png_as_wide_as_the_picture_even_with_long_titles()
    {
        var png = ScheduleBanner.Create(1, "Simpson TV Clásico", [new(DateTime.Now, new string('Ñ', 300), null), new(DateTime.Now, "Los Simpson", "T1E1")], 1280, 720);

        using var image = SkiaSharp.SKBitmap.Decode(png);
        Assert.Equal(1280, image.Width);
        Assert.InRange(image.Height, 100, 180); // It must leave most of the picture free.
    }

    [Fact]
    public void Overlays_use_the_inputs_that_follow_the_silent_track()
    {
        var output = new OutputSettings(720, 4000, MediaBrowser.Model.Entities.HardwareAccelerationType.none, null);
        string Filter(FileInput input) => FfmpegCommand.Build(output, input, TimeSpan.FromMinutes(1), TimeSpan.Zero, new Artwork("m.pgm", "b.png"))
            .SkipWhile(argument => argument != "-filter_complex").Skip(1).First();

        Assert.StartsWith("[1:v]format=gray", Filter(new FileInput("a.mkv", TimeSpan.Zero, 0)));
        Assert.Contains("[framed][2:v]", Filter(new FileInput("a.mkv", TimeSpan.Zero, 0)));
        Assert.Contains("[framed][3:v]", Filter(new FileInput("a.mkv", TimeSpan.Zero, null)));
    }

    [Fact]
    public void The_logo_is_drawn_inside_the_program_and_below_the_crt_look()
    {
        var output = new OutputSettings(720, 4000, MediaBrowser.Model.Entities.HardwareAccelerationType.none, null);
        var args = FfmpegCommand.Build(output, new FileInput("a.mkv", TimeSpan.Zero, 0), TimeSpan.FromMinutes(1), TimeSpan.Zero, new Artwork("m.pgm", null, "l.png"));
        var filter = args.SkipWhile(argument => argument != "-filter_complex").Skip(1).First();

        Assert.Equal(["file:a.mkv", "file:l.png", "file:m.pgm"], args.Where((_, index) => index > 0 && args[index - 1] == "-i"));
        Assert.True(filter.IndexOf("[program][1:v]", StringComparison.Ordinal) < filter.IndexOf(",pad=", StringComparison.Ordinal));
        Assert.StartsWith("[2:v]format=gray", filter);
        Assert.True(filter.IndexOf("[program][1:v]", StringComparison.Ordinal) < filter.IndexOf("maskedmerge", StringComparison.Ordinal));
    }

    [Fact]
    public void A_card_is_read_only_once()
    {
        var output = new OutputSettings(720, 4000, HardwareAccelerationType.none, null);

        var args = FfmpegCommand.Build(output, new FileInput("c.png", TimeSpan.Zero, null, IsCard: true), TimeSpan.FromSeconds(8), TimeSpan.Zero);

        Assert.DoesNotContain("-loop", args);
        Assert.Contains("tpad=stop=-1:stop_mode=clone", args[args.IndexOf("-filter_complex") + 1]);
    }

    [Fact]
    public void A_mask_has_one_byte_per_point()
    {
        var file = CrtMask.Create(new CrtLook(true, true, 20, 1), 64, 36);

        Assert.Equal("P5\n64 36\n255\n"u8.ToArray(), file[..13]);
        Assert.Equal(13 + (64 * 36), file.Length);
    }

    [Fact]
    public void A_viewer_who_joins_later_gets_what_follows()
    {
        var buffer = new BroadcastBuffer(TimeSpan.Zero);
        buffer.Append([1]);
        Thread.Sleep(20);
        using var reader = buffer.OpenReader();
        buffer.Append([2]);
        var data = new byte[1];

        Assert.Equal(1, reader.Read(data));
        Assert.Equal(2, data[0]);
        Assert.Equal(0, reader.Read(data));
    }

    [Theory]
    [InlineData(255, 213, 33)] // A yellow logo.
    [InlineData(217, 45, 138)]
    [InlineData(0, 60, 180)]
    public void The_color_of_a_card_comes_from_the_logo_and_leaves_the_text_readable(byte red, byte green, byte blue)
    {
        using var logo = new SkiaSharp.SKBitmap(60, 30);
        logo.Erase(SkiaSharp.SKColors.White);
        logo.Erase(new SkiaSharp.SKColor(red, green, blue), new SkiaSharp.SKRectI(0, 0, 20, 30));

        var color = ChannelArt.ColorOf(logo);
        var dark = ChannelArt.Darken(color);

        Assert.Equal((red, green, blue), (color.Red, color.Green, color.Blue));
        Assert.True(((0.2126 * dark.Red) + (0.7152 * dark.Green) + (0.0722 * dark.Blue)) / 255 <= 0.21);
    }

    [Fact]
    public void A_card_fills_the_picture_even_without_any_image()
    {
        CardProgram[] programs = [new(DateTime.Now, new string('Ñ', 300), null, "no-existe.jpg"), new(DateTime.Now, "Los Simpson", "T1E1")];

        using var image = SkiaSharp.SKBitmap.Decode(ChannelArt.CreateCard("Canal", null, programs, 1280, 720));

        Assert.Equal((1280, 720), (image.Width, image.Height));
    }

    [Fact]
    public void Menu_options_change_one_thing_and_show_the_new_state()
    {
        var look = new DeviceLook(Crt: true, Curvature: true, Vignette: true, Intensity: 20, Density: 2, Banner: true);
        DeviceLook? Pick(DeviceLook from, string title) => PlayerMenu.Options(from).Single(option => option.Title.StartsWith(title, StringComparison.Ordinal)).Apply(from);

        Assert.Equal(look with { Intensity = 50 }, Pick(look, "CRT: líneas fuertes"));
        Assert.Equal(look with { Curvature = false }, Pick(look, "CRT: quitar curvatura"));
        Assert.Null(Pick(look, "Restablecer"));

        var off = Pick(look, "CRT: apagar")!;
        Assert.Null(off.ToPicture().Crt);
        Assert.Equal(look, Pick(off, "CRT: encender"));
        Assert.DoesNotContain(PlayerMenu.Options(look), option => option.Title.Contains("normales"));
    }

    [Fact]
    public void Menu_options_are_shown_without_language_or_codec()
    {
        var look = new DeviceLook(true, true, true, 20, 2, true);

        Assert.All(PlayerMenu.Options(look), option => Assert.Equal(option.Title, PlayerMenu.ToTrack(option.Title, 1000).DisplayTitle));
    }

    private static byte[] Packets(params byte[] counters) => counters.SelectMany(counter =>
    {
        var packet = new byte[188];
        packet[0] = 0x47;
        packet[1] = 0x01;
        packet[3] = (byte)(0x10 | counter);
        return packet;
    }).ToArray();

    private static IEnumerable<int> Counters(byte[] packets) => packets.Chunk(188).Select(packet => packet[3] & 0x0F);
}
