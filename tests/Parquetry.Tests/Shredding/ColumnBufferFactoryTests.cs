using System.Buffers;
using Parquetry.Memory;
using Parquetry.ParquetEncoding;
using Parquetry.Schema;
using Parquetry.Shredding;
using Parquetry.Tests.Support;
using Xunit;

namespace Parquetry.Tests.Shredding;

/// <summary>
/// Checks the buffer and the page writer that are created for a column.
/// </summary>
public class ColumnBufferFactoryTests
{
    /// <summary>
    /// The buffer holds values of the .NET type that the column's Parquet
    /// type stores.
    /// </summary>
    [Fact]
    public void Buffer_is_typed_by_the_columns_type()
    {
        var pool = new BufferPool();
        var factory = new ColumnBufferFactory(new FakeEncoderFactory(bytesPerValue: 3));

        Assert.IsType<ColumnBuffer<bool>>(Create(factory, PhysicalType.Boolean, pool));
        Assert.IsType<ColumnBuffer<int>>(Create(factory, PhysicalType.Int32, pool));
        Assert.IsType<ColumnBuffer<long>>(Create(factory, PhysicalType.Int64, pool));
        Assert.IsType<ColumnBuffer<float>>(Create(factory, PhysicalType.Float, pool));
        Assert.IsType<ColumnBuffer<double>>(Create(factory, PhysicalType.Double, pool));
    }

    /// <summary>
    /// The encoder factory is asked once for the column, and the pages are
    /// written with the encoder it gives.
    /// </summary>
    [Fact]
    public void Pages_are_written_with_the_encoder_the_encoder_factory_gives()
    {
        var pool = new BufferPool();
        var encoders = new FakeEncoderFactory(bytesPerValue: 3);
        var column = new ColumnSchema("id", PhysicalType.Int64);
        using var pages = new SegmentedBuffer(pool);

        using var buffer = new ColumnBufferFactory(encoders).Create(column, pages, pool);
        var typed = Assert.IsType<ColumnBuffer<long>>(buffer);
        typed.Append(1);
        typed.Append(2);
        buffer.FlushPage();

        Assert.Equal([column], encoders.Columns);
        Assert.Same(column, buffer.Writer.Column);
        Assert.Equal(FakeEncoderFactory.FirstEncodingId, buffer.Writer.EncodingId);
        Assert.Equal(2, buffer.Writer.ValueCount);
        Assert.Equal(
            Enumerable.Repeat(FakeEncoder<long>.Filler, 6),
            pages.AsSequence().Slice(pages.Length - 6).ToArray());
    }

    /// <summary>A missing column or encoder factory is refused.</summary>
    [Fact]
    public void Missing_column_or_encoder_factory_is_refused()
    {
        var pool = new BufferPool();
        using var pages = new SegmentedBuffer(pool);

        Assert.Throws<ArgumentNullException>(() => new ColumnBufferFactory(new ParquetEncoderFactory()).Create(null!, pages, pool));
        Assert.Throws<ArgumentNullException>(() => new ColumnBufferFactory(null!));
    }

    /// <summary>
    /// An encoder factory that gives no encoder is reported when the buffer
    /// is created, and nothing stays rented.
    /// </summary>
    [Fact]
    public void Encoder_factory_that_gives_no_encoder_is_reported()
    {
        var pool = new BufferPool();
        using var pages = new SegmentedBuffer(pool);
        var factory = new ColumnBufferFactory(new NoEncoderFactory());

        Assert.Throws<ArgumentNullException>(() => factory.Create(new ColumnSchema("id", PhysicalType.Int64), pages, pool));
        Assert.Equal(0, pool.RentedBytes);
    }

    private sealed class NoEncoderFactory : IParquetEncoderFactory
    {
        public IParquetEncoder<TValue> Create<TValue>(ColumnSchema column)
            where TValue : unmanaged => null!;
    }

    private static ColumnBuffer Create(ColumnBufferFactory factory, PhysicalType type, BufferPool pool)
    {
        using var pages = new SegmentedBuffer(pool);
        using var buffer = factory.Create(new ColumnSchema("x", type), pages, pool);
        return buffer;
    }
}
