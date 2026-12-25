using System.Diagnostics;
using Jellyfin.Plugin.NostalgiaTV.Configuration;
using Jellyfin.Plugin.NostalgiaTV.Scheduling;
using MediaBrowser.Controller.Library;
using MediaBrowser.Model.Dto;
using MediaBrowser.Model.Entities;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.NostalgiaTV.Streaming;

/// <summary>
/// One channel on air: plays its schedule, file after file, as a single endless MPEG-TS stream.
/// Exists while somebody watches; Jellyfin closes it when the last viewer leaves.
/// </summary>
public sealed class ChannelStream : ILiveStream, IDirectStreamProvider
{
    /// <summary>How far ahead of the clock it encodes, so that a player can fill its buffer at once.</summary>
    private static readonly TimeSpan Lead = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan MaximumLag = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan SuspendAfter = TimeSpan.FromMinutes(1);
    private static readonly TimeSpan OpenTimeout = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan MinimumPiece = TimeSpan.FromSeconds(1);

    /// <summary>How long the test card airs before looking for the files again.</summary>
    private static readonly TimeSpan TestCardLength = TimeSpan.FromMinutes(1);

    /// <summary>Read in one go: about a tenth of a second, so that a channel does not wake the processor for every few packets.</summary>
    private const int BlockPackets = 350;

    /// <summary>Replacements that may fail in a row before the test card.</summary>
    private const int MaximumReplacements = 3;

    /// <summary>MPEG-TS clocks count 33 bits at 90 kHz and start over every 26.5 hours.</summary>
    private static readonly TimeSpan ClockPeriod = TimeSpan.FromSeconds((1L << 33) / 90000d);

    private readonly ChannelStreamFactory _factory;
    private readonly ChannelConfiguration _channel;
    private readonly PictureLook _look;
    private readonly BroadcastBuffer _buffer = new(Lead);
    private readonly TsPacketRewriter _rewriter = new();
    private readonly CancellationTokenSource _closing = new();
    private readonly TaskCompletionSource _onAir = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private OutputSettings _output;
    private MediaSourceInfo _mediaSource;
    private Task _broadcast = Task.CompletedTask;

    internal ChannelStream(ChannelStreamFactory factory, ChannelConfiguration channel, PictureLook look, MediaSourceInfo mediaSource, OutputSettings output)
    {
        _look = look;
        _factory = factory;
        _channel = channel;
        _mediaSource = mediaSource;
        _output = output;
        OriginalStreamId = mediaSource.Id;
    }

    private enum Outcome
    {
        Finished,
        Interrupted,
        Lagging
    }

    public int ConsumerCount { get; set; } = 1;

    public string OriginalStreamId { get; set; }

    public string TunerHostId => string.Empty;

    public bool EnableStreamSharing { get; private set; } = true;

    public string UniqueId { get; } = Guid.NewGuid().ToString("N");

    public MediaSourceInfo MediaSource
    {
        get
        {
            // Jellyfin marks the video of every Live TV plugin as interlaced (LiveTvMediaSourceProvider.Normalize),
            // which would force a second, needless transcode. It reads this property again afterwards.
            foreach (var stream in _mediaSource.MediaStreams.Where(stream => stream.Type == MediaStreamType.Video))
            {
                stream.IsInterlaced = false;
            }

            return _mediaSource;
        }
        set => _mediaSource = value;
    }

    public async Task Open(CancellationToken openCancellationToken)
    {
        _broadcast = Task.Run(BroadcastAsync, CancellationToken.None);
        await _onAir.Task.WaitAsync(OpenTimeout, openCancellationToken).ConfigureAwait(false);
    }

    public async Task Close()
    {
        EnableStreamSharing = false;
        await _closing.CancelAsync().ConfigureAwait(false);
        await _broadcast.ConfigureAwait(false);
        _factory.ForgetArtwork(UniqueId);
    }

    public Stream GetStream() => _buffer.OpenReader();

    public void Dispose() => _closing.Dispose();

    private async Task BroadcastAsync()
    {
        var token = _closing.Token;
        try
        {
            await PlayScheduleAsync(token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            _onAir.TrySetCanceled(token);
        }
        catch (Exception error)
        {
            _factory.Logger.LogError(error, "Channel {Channel} went off air", _channel.Name);
            _onAir.TrySetException(error);
        }
        finally
        {
            EnableStreamSharing = false;
        }
    }

    private async Task PlayScheduleAsync(CancellationToken token)
    {
        // Stream timestamps are wall clock time minus this epoch, hence always in step with the guide.
        // The extra seconds keep the first timestamps positive.
        var epoch = DateTime.UtcNow - TimeSpan.FromSeconds(10);
        var airTime = DateTime.UtcNow;
        var replacements = 0;
        while (true)
        {
            token.ThrowIfCancellationRequested();
            var now = DateTime.UtcNow;
            if (airTime < now - MaximumLag)
            {
                airTime = now;
            }

            var program = _factory.GetProgramAt(_channel, airTime)
                ?? throw new InvalidOperationException($"Channel {_channel.Name} has nothing to air.");
            if (program.EndUtc - airTime < MinimumPiece)
            {
                airTime = program.EndUtc;
                continue;
            }

            if (program.CardUtc - airTime < MinimumPiece)
            {
                await AnnounceAsync(program).ConfigureAwait(false);
                continue;
            }

            var input = _factory.GetInput(_channel, program, airTime - program.StartUtc);
            if (input is null)
            {
                _factory.Logger.LogWarning("Item {Item} on channel {Channel} has no file", program.ItemId, _channel.Name);
                if (TryReplace(program))
                {
                    continue;
                }
            }

            var end = input is null ? EndOfTestCard(program) : program.CardUtc;
            var (outcome, reached) = await PlayAsync(input, airTime, end, epoch, token).ConfigureAwait(false);
            if (input is null)
            {
                ThrowIfFailed();
            }
            else if (!Failed(outcome, airTime, reached))
            {
                replacements = 0;
            }
            else
            {
                if (TryReplace(program))
                {
                    continue;
                }

                end = EndOfTestCard(program);
                (outcome, reached) = await PlayAsync(null, airTime, end, epoch, token).ConfigureAwait(false);
                ThrowIfFailed();
            }

            airTime = outcome switch
            {
                Outcome.Finished => end,
                Outcome.Lagging => DateTime.UtcNow,
                _ => reached
            };

            void ThrowIfFailed()
            {
                if (Failed(outcome, airTime, reached))
                {
                    throw new InvalidOperationException("ffmpeg cannot produce video; see the previous log entries.");
                }
            }
        }

        async Task AnnounceAsync(ScheduledProgram program)
        {
            var card = await _factory.GetCardAsync(_channel, program.EndUtc, _output, UniqueId, token).ConfigureAwait(false);
            var input = card is null ? null : new FileInput(card, TimeSpan.Zero, null, IsCard: true);
            var (outcome, reached) = await PlayAsync(input, airTime, program.EndUtc, epoch, token).ConfigureAwait(false);
            if (Failed(outcome, airTime, reached))
            {
                throw new InvalidOperationException("ffmpeg cannot produce video; see the previous log entries.");
            }

            airTime = outcome switch
            {
                Outcome.Finished => program.EndUtc,
                Outcome.Lagging => DateTime.UtcNow,
                _ => reached
            };
        }

        bool TryReplace(ScheduledProgram program) => replacements++ < MaximumReplacements && _factory.Replace(_channel, program, airTime);

        DateTime EndOfTestCard(ScheduledProgram program) =>
            program.CardUtc - airTime > TestCardLength ? airTime + TestCardLength : program.CardUtc;
    }

    private static bool Failed(Outcome outcome, DateTime fromUtc, DateTime reached) =>
        outcome == Outcome.Interrupted && reached - fromUtc < MinimumPiece;

    /// <summary>
    /// Airs one file (or a test card). The channel gives up the hardware only if the same program works without it:
    /// otherwise the damaged part is the file.
    /// </summary>
    private async Task<(Outcome Outcome, DateTime Reached)> PlayAsync(FileInput? input, DateTime fromUtc, DateTime toUtc, DateTime epoch, CancellationToken token)
    {
        var result = await RunAsync(_output, input, fromUtc, toUtc, epoch, token).ConfigureAwait(false);
        if (!_output.IsHardware || !Failed(result.Outcome, fromUtc, result.Reached))
        {
            return result;
        }

        var software = _output with { Hardware = HardwareAccelerationType.none };
        result = await RunAsync(software, input, fromUtc, toUtc, epoch, token).ConfigureAwait(false);
        if (!Failed(result.Outcome, fromUtc, result.Reached))
        {
            _factory.Logger.LogWarning("{Encoder} does not work here; channel {Channel} continues in software", _output.VideoEncoder, _channel.Name);
            _output = software;
        }

        return result;
    }

    /// <summary>Airs one file (or a test card) and tells up to what moment it got.</summary>
    private async Task<(Outcome Outcome, DateTime Reached)> RunAsync(OutputSettings settings, FileInput? input, DateTime fromUtc, DateTime toUtc, DateTime epoch, CancellationToken token)
    {
        var isCard = input?.IsCard == true;
        var artwork = new Artwork(
            _factory.GetMask(_look.Crt, settings),
            _look.Banner && !isCard ? _factory.GetBanner(_channel, fromUtc, settings, UniqueId) : null,
            _look.Logo && !isCard ? await _factory.GetCornerLogoAsync(_channel, settings, token).ConfigureAwait(false) : null);
        using var process = new Process { StartInfo = new ProcessStartInfo(_factory.FfmpegPath)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true
        } };
        foreach (var argument in FfmpegCommand.Build(settings, input, toUtc - fromUtc, fromUtc - epoch, artwork))
        {
            process.StartInfo.ArgumentList.Add(argument);
        }

        _factory.Logger.LogInformation("Channel {Channel} airs {File} from {Seek} with {Encoder}", _channel.Name, input?.Path ?? "a test card", input?.Seek, settings.VideoEncoder);
        process.Start();
        var errors = ReadLastLinesAsync(process.StandardError);
        var reached = fromUtc;
        try
        {
            var output = process.StandardOutput.BaseStream;
            var block = new byte[TsPacketRewriter.PacketSize * BlockPackets];
            while (true)
            {
                var length = await output.ReadAtLeastAsync(block, block.Length / 2, false, token).ConfigureAwait(false);
                if (length == 0)
                {
                    break;
                }

                // Complete the last packet, so that every chunk can be read on its own.
                var missing = (TsPacketRewriter.PacketSize - (length % TsPacketRewriter.PacketSize)) % TsPacketRewriter.PacketSize;
                length += await output.ReadAtLeastAsync(block.AsMemory(length, missing), missing, false, token).ConfigureAwait(false);
                var chunk = block[..(length / TsPacketRewriter.PacketSize * TsPacketRewriter.PacketSize)];
                if (_rewriter.Rewrite(chunk) is { } clock)
                {
                    reached = Nearest(epoch + clock, reached);
                }

                _buffer.Append(chunk);
                _onAir.TrySetResult();
                if (!await KeepPaceAsync(reached, token).ConfigureAwait(false))
                {
                    return (Outcome.Lagging, reached);
                }
            }

            await process.WaitForExitAsync(token).ConfigureAwait(false);
            if (process.ExitCode == 0)
            {
                return (Outcome.Finished, reached);
            }

            _factory.Logger.LogWarning("ffmpeg ended with code {Code} on {File}: {Errors}", process.ExitCode, input?.Path, await errors.ConfigureAwait(false));
            return (Outcome.Interrupted, reached);
        }
        finally
        {
            if (!process.HasExited)
            {
                process.Kill();
                await process.WaitForExitAsync(CancellationToken.None).ConfigureAwait(false);
            }
        }
    }

    /// <summary>
    /// Not reading ffmpeg's output is what slows it down: it blocks once the pipe is full.
    /// Returns false when the broadcast is too far behind the clock to continue from here.
    /// </summary>
    private async Task<bool> KeepPaceAsync(DateTime reached, CancellationToken token)
    {
        while (_buffer.IdleTime > SuspendAfter)
        {
            await Task.Delay(250, token).ConfigureAwait(false);
        }

        var ahead = reached - DateTime.UtcNow;
        if (ahead > Lead)
        {
            await Task.Delay(ahead - Lead, token).ConfigureAwait(false);
        }

        return ahead > -MaximumLag;
    }

    /// <summary>Undoes the clock's wrap-around: the right moment is the one closest to the previous.</summary>
    private static DateTime Nearest(DateTime moment, DateTime previous) =>
        moment + (Math.Round((previous - moment) / ClockPeriod) * ClockPeriod);

    private static async Task<string> ReadLastLinesAsync(StreamReader reader)
    {
        var lines = new Queue<string>();
        while (await reader.ReadLineAsync().ConfigureAwait(false) is { } line)
        {
            lines.Enqueue(line);
            if (lines.Count > 10)
            {
                lines.Dequeue();
            }
        }

        return string.Join(Environment.NewLine, lines);
    }
}
