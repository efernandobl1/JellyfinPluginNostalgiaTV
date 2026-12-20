namespace Jellyfin.Plugin.NostalgiaTV.Streaming;

/// <summary>The last minute of a broadcast, kept in memory and read by any number of viewers.</summary>
internal sealed class BroadcastBuffer(TimeSpan joinDelay)
{
    private static readonly TimeSpan Retention = TimeSpan.FromMinutes(1);

    private readonly Lock _lock = new();
    private readonly Queue<Chunk> _chunks = new();
    private long _firstSequence;
    private int _readers;
    private DateTime _idleSinceUtc = DateTime.UtcNow;

    /// <summary>How long nobody has been reading; zero while somebody is.</summary>
    public TimeSpan IdleTime
    {
        get
        {
            lock (_lock)
            {
                return _readers > 0 ? TimeSpan.Zero : DateTime.UtcNow - _idleSinceUtc;
            }
        }
    }

    public void Append(byte[] data)
    {
        lock (_lock)
        {
            var now = DateTime.UtcNow;
            _chunks.Enqueue(new Chunk(now, data));
            while (_chunks.Peek().AddedUtc < now - Retention)
            {
                _chunks.Dequeue();
                _firstSequence++;
            }
        }
    }

    /// <summary>Starts <c>joinDelay</c> in the past, which is what should be on screen right now.</summary>
    public Stream OpenReader()
    {
        lock (_lock)
        {
            _readers++;
            var joinAt = DateTime.UtcNow - joinDelay;
            return new Reader(this, _firstSequence + _chunks.TakeWhile(chunk => chunk.AddedUtc < joinAt).Count());
        }
    }

    private byte[]? Get(ref long sequence, ref int offset)
    {
        lock (_lock)
        {
            if (sequence < _firstSequence)
            {
                // This viewer fell more than a minute behind: skip to what is still available.
                sequence = _firstSequence;
                offset = 0;
            }

            var index = sequence - _firstSequence;
            return index < _chunks.Count ? _chunks.ElementAt((int)index).Data : null;
        }
    }

    private void Release()
    {
        lock (_lock)
        {
            _readers--;
            _idleSinceUtc = DateTime.UtcNow;
        }
    }

    private sealed record Chunk(DateTime AddedUtc, byte[] Data);

    /// <summary>Returns 0 when it catches up; Jellyfin's live stream endpoint then polls for more.</summary>
    private sealed class Reader(BroadcastBuffer buffer, long sequence) : Stream
    {
        private long _sequence = sequence;
        private int _offset;
        private bool _released;

        public override bool CanRead => true;

        public override bool CanSeek => false;

        public override bool CanWrite => false;

        public override long Length => throw new NotSupportedException();

        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }

        public override int Read(Span<byte> destination)
        {
            if (buffer.Get(ref _sequence, ref _offset) is not { } data)
            {
                return 0;
            }

            var count = Math.Min(destination.Length, data.Length - _offset);
            data.AsSpan(_offset, count).CopyTo(destination);
            _offset += count;
            if (_offset == data.Length)
            {
                _sequence++;
                _offset = 0;
            }

            return count;
        }

        public override int Read(byte[] destination, int offset, int count) => Read(destination.AsSpan(offset, count));

        public override ValueTask<int> ReadAsync(Memory<byte> destination, CancellationToken cancellationToken = default) =>
            cancellationToken.IsCancellationRequested ? ValueTask.FromCanceled<int>(cancellationToken) : ValueTask.FromResult(Read(destination.Span));

        public override Task<int> ReadAsync(byte[] destination, int offset, int count, CancellationToken cancellationToken) =>
            ReadAsync(destination.AsMemory(offset, count), cancellationToken).AsTask();

        public override void Flush()
        {
        }

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        public override void SetLength(long value) => throw new NotSupportedException();

        public override void Write(byte[] source, int offset, int count) => throw new NotSupportedException();

        protected override void Dispose(bool disposing)
        {
            if (disposing && !_released)
            {
                _released = true;
                buffer.Release();
            }

            base.Dispose(disposing);
        }
    }
}
