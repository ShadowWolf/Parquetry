using System.Buffers;

namespace Parquetry.Memory;

/// <summary>
/// Bytes written one after another into arrays rented from a pool. Growing
/// never copies bytes that were already written.
/// </summary>
internal sealed class SegmentedBuffer(BufferPool pool) : IBufferWriter<byte>, IDisposable
{
    /// <summary>The size of the first array.</summary>
    internal const int MinSegmentSize = 4 * 1024;

    /// <summary>The largest array rented unless a caller asks for more.</summary>
    internal const int MaxSegmentSize = 1024 * 1024;

    private Segment? _first;
    private Segment? _last;

    /// <summary>The number of bytes written.</summary>
    public long Length { get; private set; }

    /// <inheritdoc />
    public Span<byte> GetSpan(int sizeHint = 0)
    {
        var segment = SegmentWithRoom(sizeHint);
        return segment.Array.AsSpan(segment.Written);
    }

    /// <inheritdoc />
    public Memory<byte> GetMemory(int sizeHint = 0)
    {
        var segment = SegmentWithRoom(sizeHint);
        return segment.Array.AsMemory(segment.Written);
    }

    /// <inheritdoc />
    public void Advance(int count)
    {
        if (_last is null || count < 0 || count > _last.Array.Length - _last.Written)
        {
            throw new ArgumentOutOfRangeException(nameof(count));
        }

        _last.Written += count;
        Length += count;
    }

    /// <summary>
    /// Returns the bytes written so far. The result is valid until the next
    /// write or until the buffer is disposed.
    /// </summary>
    public ReadOnlySequence<byte> AsSequence()
    {
        if (_first is null || _last is null)
        {
            return ReadOnlySequence<byte>.Empty;
        }

        _last.SetWrittenMemory();
        return new ReadOnlySequence<byte>(_first, 0, _last, _last.Written);
    }

    /// <summary>
    /// Returns the arrays to the pool and leaves the buffer empty.
    /// </summary>
    public void Dispose()
    {
        for (var segment = _first; segment is not null; segment = (Segment?)segment.Next)
        {
            pool.Return(segment.Array);
        }

        _first = null;
        _last = null;
        Length = 0;
    }

    private Segment SegmentWithRoom(int sizeHint)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(sizeHint);
        var needed = Math.Max(sizeHint, 1);
        if (_last is not null && _last.Array.Length - _last.Written >= needed)
        {
            return _last;
        }

        // Each array is as large as everything written before it, within
        // the two limits, so a buffer that stays small rents little.
        var size = (int)Math.Clamp(Length, MinSegmentSize, MaxSegmentSize);
        var segment = new Segment(pool.Rent<byte>(Math.Max(size, needed)));
        if (_last is null)
        {
            _first = segment;
        }
        else
        {
            _last.Append(segment);
        }

        _last = segment;
        return segment;
    }

    private sealed class Segment(byte[] array) : ReadOnlySequenceSegment<byte>
    {
        public byte[] Array { get; } = array;

        public int Written { get; set; }

        public void SetWrittenMemory() => Memory = Array.AsMemory(0, Written);

        public void Append(Segment next)
        {
            SetWrittenMemory();
            next.RunningIndex = RunningIndex + Written;
            Next = next;
        }
    }
}
