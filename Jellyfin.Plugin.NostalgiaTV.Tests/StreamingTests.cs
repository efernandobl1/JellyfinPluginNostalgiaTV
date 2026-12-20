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
