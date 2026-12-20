using System.Buffers;
using Parquetry.Memory;
using Xunit;

namespace Parquetry.Tests.Memory;

/// <summary>
/// Checks the buffer that holds pages and the footer before they are sent.
/// </summary>
public class SegmentedBufferTests
{
    /// <summary>A buffer nothing was written to is empty.</summary>
    [Fact]
    public void New_buffer_is_empty()
    {
        using var buffer = new SegmentedBuffer(new BufferPool());

        Assert.Equal(0, buffer.Length);
        Assert.True(buffer.AsSequence().IsEmpty);
    }

    /// <summary>
    /// Bytes written in pieces of many sizes come back in order, across
    /// more than one rented array.
    /// </summary>
    [Fact]
    public void Returns_the_bytes_in_the_order_written()
    {
        var expected = new byte[300_000];
        new Random(1).NextBytes(expected);
        using var buffer = new SegmentedBuffer(new BufferPool());

        var written = 0;
        var size = 1;
        while (written < expected.Length)
        {
            var count = Math.Min(size, expected.Length - written);
            buffer.Write(expected.AsSpan(written, count));
            written += count;
            size = (size * 3) + 1;
        }

        Assert.Equal(expected.Length, buffer.Length);
        Assert.False(buffer.AsSequence().IsSingleSegment);
        Assert.Equal(expected, buffer.AsSequence().ToArray());
    }

    /// <summary>
    /// A request for more room than the largest array the buffer rents on
    /// its own is still met in one piece.
    /// </summary>
    [Fact]
    public void Gives_at_least_the_room_asked_for()
    {
        using var buffer = new SegmentedBuffer(new BufferPool());
        buffer.GetSpan(1)[0] = 7;
        buffer.Advance(1);

        var large = SegmentedBuffer.MaxSegmentSize + 1;
        var span = buffer.GetSpan(large);
        Assert.True(span.Length >= large);
        span[..large].Fill(9);
        buffer.Advance(large);

        Assert.True(buffer.GetMemory(100).Length >= 100);
        Assert.Equal(large + 1, buffer.Length);
        var bytes = buffer.AsSequence().ToArray();
        Assert.Equal(7, bytes[0]);
        Assert.All(bytes[1..], value => Assert.Equal(9, value));
    }

    /// <summary>
    /// Advancing past the room that was handed out is an error, and so is
    /// advancing before any room was asked for.
    /// </summary>
    [Fact]
    public void Rejects_an_advance_past_the_room_given()
    {
        using var buffer = new SegmentedBuffer(new BufferPool());
        Assert.Throws<ArgumentOutOfRangeException>(() => buffer.Advance(1));

        var room = buffer.GetSpan(1).Length;
        Assert.Throws<ArgumentOutOfRangeException>(() => buffer.Advance(room + 1));
        Assert.Throws<ArgumentOutOfRangeException>(() => buffer.Advance(-1));
    }

    /// <summary>A disposed buffer is empty and can be written to again.</summary>
    [Fact]
    public void Is_empty_and_usable_after_dispose()
    {
        var buffer = new SegmentedBuffer(new BufferPool());
        buffer.Write(new byte[10_000]);

        buffer.Dispose();
        Assert.Equal(0, buffer.Length);
        Assert.True(buffer.AsSequence().IsEmpty);

        buffer.Write<byte>([1, 2, 3]);
        Assert.Equal([1, 2, 3], buffer.AsSequence().ToArray());
        buffer.Dispose();
    }

    /// <summary>
    /// The buffer rents at least as many bytes as it holds, and disposing
    /// it returns every array, however many times it is disposed.
    /// </summary>
    [Fact]
    public void Returns_every_array_when_disposed()
    {
        var pool = new BufferPool();
        var buffer = new SegmentedBuffer(pool);
        Assert.Equal(0, pool.RentedBytes);

        buffer.Write(new byte[100_000]);
        Assert.True(pool.RentedBytes >= 100_000);

        buffer.Dispose();
        Assert.Equal(0, pool.RentedBytes);
        buffer.Dispose();
        Assert.Equal(0, pool.RentedBytes);
    }
}
