using System.Buffers;
using Parquetry.Format;
using Parquetry.Memory;
using Parquetry.Schema;
using Parquetry.Tests.Support;
using Xunit;

namespace Parquetry.Tests.Format;

/// <summary>
/// Checks the pages a column chunk writer writes, with an encoder made for
/// the tests in place of a real one.
/// </summary>
public class ColumnChunkWriterTests
{
    // The second column of a schema, so that its index shows in an error.
    private static readonly ColumnSchema Column = new ParquetSchema(
    [
        new ColumnSchema("id", PhysicalType.Int64),
        new ColumnSchema("count", PhysicalType.Int32),
    ]).Columns[1];

    /// <summary>
    /// A page header has the encoder's number and the size the encoder
    /// gives, and the page's bytes are the ones the encoder wrote.
    /// </summary>
    [Fact]
    public void Page_has_the_encoders_number_size_and_bytes()
    {
        using var pages = new SegmentedBuffer(new BufferPool());
        var writer = new ColumnChunkWriter<int>(Column, pages, new FakeEncoder<int>(encodingId: 99, bytesPerValue: 3, countedBytesPerValue: 3));

        writer.WritePage([1, 2, 3, 4]);
        writer.WritePage([5, 6]);

        var bytes = pages.AsSequence().ToArray();
        var position = 0;
        int[] valueCounts = [4, 2];
        foreach (var valueCount in valueCounts)
        {
            var header = ThriftCompactReader.ReadStruct(bytes, ref position);
            var dataPage = (Dictionary<short, object>)header[5];
            Assert.Equal(0L, header[1]);
            Assert.Equal((long)valueCount * 3, header[2]);
            Assert.Equal((long)valueCount * 3, header[3]);
            Assert.Equal((long)valueCount, dataPage[1]);
            Assert.Equal(99L, dataPage[2]);
            Assert.Equal(3L, dataPage[3]);
            Assert.Equal(3L, dataPage[4]);

            var body = bytes.AsSpan(position, valueCount * 3);
            Assert.Equal(Enumerable.Repeat(FakeEncoder<int>.Filler, valueCount * 3), body.ToArray());
            position += body.Length;
        }

        Assert.Equal(bytes.Length, position);
        Assert.Equal(99, writer.EncodingId);
        Assert.Equal(6, writer.ValueCount);
        Assert.Equal(2, writer.PageCount);
        Assert.Equal(bytes.Length, writer.ByteCount);
        Assert.Same(Column, writer.Column);
    }

    /// <summary>
    /// An encoder that writes more or fewer bytes than it said is reported,
    /// because the page header would give the wrong size.
    /// </summary>
    [Theory]
    [InlineData(2)]
    [InlineData(4)]
    public void Encoder_that_writes_another_number_of_bytes_is_reported(int bytesPerValue)
    {
        using var pages = new SegmentedBuffer(new BufferPool());
        var writer = new ColumnChunkWriter<int>(Column, pages, new FakeEncoder<int>(encodingId: 99, bytesPerValue, countedBytesPerValue: 3));

        var error = Assert.Throws<InvalidOperationException>(() => writer.WritePage([1, 2]));

        Assert.Contains("The encoder of column 'count' at index 1 wrote", error.Message, StringComparison.Ordinal);
        Assert.Contains($"wrote {bytesPerValue * 2} bytes", error.Message, StringComparison.Ordinal);
        Assert.Contains("said it would write 6.", error.Message, StringComparison.Ordinal);
        Assert.Equal(0, writer.ValueCount);
        Assert.Equal(0, writer.PageCount);
        Assert.Equal(0, writer.ByteCount);
    }

    /// <summary>
    /// A writer for values of one type is not created for a column that
    /// stores another, and it needs its column, its page memory, and its
    /// encoder.
    /// </summary>
    [Fact]
    public void Writer_is_not_created_from_parts_that_do_not_fit()
    {
        using var pages = new SegmentedBuffer(new BufferPool());
        var longEncoder = new FakeEncoder<long>(encodingId: 99, bytesPerValue: 3, countedBytesPerValue: 3);
        var intEncoder = new FakeEncoder<int>(encodingId: 99, bytesPerValue: 3, countedBytesPerValue: 3);

        var error = Assert.Throws<ArgumentException>(() => new ColumnChunkWriter<long>(Column, pages, longEncoder));
        Assert.Contains("Column 'count' at index 1 stores Int32 values, not Int64 values.", error.Message, StringComparison.Ordinal);
        Assert.Throws<ArgumentNullException>(() => new ColumnChunkWriter<int>(null!, pages, intEncoder));
        Assert.Throws<ArgumentNullException>(() => new ColumnChunkWriter<int>(Column, null!, intEncoder));
        Assert.Throws<ArgumentNullException>(() => new ColumnChunkWriter<int>(Column, pages, null!));
    }
}
