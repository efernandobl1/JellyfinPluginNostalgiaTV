namespace Jellyfin.Plugin.NostalgiaTV.Streaming;

/// <summary>
/// Joins the MPEG-TS output of successive ffmpeg processes. Each process restarts its continuity
/// counters, which players read as packet loss, so they are renumbered here. Also reads the clock.
/// </summary>
internal sealed class TsPacketRewriter
{
    public const int PacketSize = 188;
    private const int NullPacketPid = 0x1FFF;

    private readonly Dictionary<int, byte> _counters = [];

    /// <summary>Renumbers whole packets in place and returns the last clock reference found, if any.</summary>
    public TimeSpan? Rewrite(Span<byte> packets)
    {
        TimeSpan? clock = null;
        for (; packets.Length >= PacketSize; packets = packets[PacketSize..])
        {
            if (packets[0] != 0x47)
            {
                throw new InvalidDataException("MPEG-TS packet without sync byte.");
            }

            var pid = ((packets[1] & 0x1F) << 8) | packets[2];
            if (pid == NullPacketPid)
            {
                continue;
            }

            var hasPayload = (packets[3] & 0x10) != 0;
            var hasAdaptation = (packets[3] & 0x20) != 0;

            // The counter only advances on packets that carry payload.
            var known = _counters.TryGetValue(pid, out var counter);
            if (hasPayload)
            {
                counter = known ? (byte)((counter + 1) & 0x0F) : (byte)0;
                _counters[pid] = counter;
            }

            packets[3] = (byte)((packets[3] & 0xF0) | counter);

            if (hasAdaptation && packets[4] > 0 && (packets[5] & 0x10) != 0)
            {
                var ticks90KHz = ((long)packets[6] << 25) | ((long)packets[7] << 17) | ((long)packets[8] << 9)
                    | ((long)packets[9] << 1) | ((long)packets[10] >> 7);
                clock = TimeSpan.FromSeconds(ticks90KHz / 90000d);
            }
        }

        return clock;
    }
}
